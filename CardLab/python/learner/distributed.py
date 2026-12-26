"""Share post-game work across idle simulators without crossing a weight update."""
from __future__ import annotations

from collections import deque
from concurrent.futures import FIRST_COMPLETED, ProcessPoolExecutor, wait
from contextlib import suppress
from heapq import heappop, heappush
from time import perf_counter

from .arena import Episode, play
from .continuations import prepare_reviews, run_reviews


def independent_blocks(chunks, parents, revisit):
    """Do not split a later choice from any earlier choice that needs its lesson.

    Each chunk keeps the original inference batch, branch order and random
    seeds. Transport the links as objects, since id() is process-local.
    """
    block, awaiting = [], set()
    for chunk in chunks:
        rows = []
        for _, probe, pair, seeds in chunk:
            earlier = parents.get(id(probe))
            awaiting.discard(id(probe))
            if earlier is not None:
                awaiting.add(id(earlier))
            rows.append((probe, pair, seeds, earlier, revisit.get(id(probe))))
        block.append(rows)
        if not awaiting:
            yield block
            block = []
    if block:
        raise RuntimeError("赛后复验缺少关联的前一步")


def deal(client, predict, setup, episode, budget, save):
    game, probes, meta, cards, log, name = play(
        client, setup, [episode], predict, budget=budget, save_first=save, defer_review=True)
    game.meta_cards = cards
    catalog = {card["id"]:card for card in setup["cards"]}
    chunks, parents, revisit = prepare_reviews(catalog, predict, [game], [probes], budget)
    blocks = list(independent_blocks(chunks, parents, revisit))
    return game, meta, log, name, blocks


def review(client, predict, log, name, block, budget, revisions):
    """The judge restores and verifies the replay. Models only see actor views."""
    catalog = {card["id"]:card for card in log["setup"]["cards"]}
    status = client.request("load", game=name, replay=log)
    try:
        if status["revision"] != len(log["steps"]) or status.get("winner") not in (0, 1):
            raise RuntimeError("赛后复验未能恢复已结束的对局")
        change = Episode(log["seed"], log["first"])
        change.final = status
        change.revoked_estimates = set()
        change.foresight = [dict(revision=r) for r in revisions]
        chunks, parents, revisit = [], {}, {}
        for rows in block:
            chunk = []
            for q, pair, seeds, earlier, pending in rows:
                if q.point.game != name:
                    raise RuntimeError("复验局面和对局不匹配")
                if earlier is not None:
                    parents[id(q)] = earlier
                if pending is not None:
                    revisit[id(q)] = pending
                chunk.append((change, q, pair, seeds))
            chunks.append(chunk)
        run_reviews(client, catalog, predict, budget, {name:status["revision"]}, chunks, parents, revisit)
        return change
    finally:
        with suppress(Exception):
            client.drop(name)


def finish(game, meta, results):
    """Reduce in original order even when another worker returned first."""
    plans = {entry["revision"]:entry for entry in game.foresight}
    seen = {row[0] for row in game.preferences}
    if not hasattr(game,"proof_sources"):
        game.proof_sources = {}
    if not hasattr(game,"proof_kinds"):
        game.proof_kinds = {}
    if not hasattr(game,"branch_sources") or len(game.branch_sources)!=len(game.branch_comparisons):
        game.branch_sources = [()]*len(game.branch_comparisons)
    if not hasattr(game,"branch_kinds") or len(game.branch_kinds)!=len(game.branch_comparisons):
        game.branch_kinds = [""]*len(game.branch_comparisons)
    for delta in results:
        if delta.seed != game.seed or delta.final["winner"] != game.final["winner"]:
            raise RuntimeError("复验任务与训练对局不一致")
        game.counts.update(delta.counts)
        game.depth = max(game.depth, delta.depth)
        # Keep provenance aligned even if a worker returned legacy rows.
        # An ambiguous sample index cannot certify either comparison.
        sources = getattr(delta,"proof_sources",{})
        kinds = getattr(delta,"proof_kinds",{})
        for index,*_ in delta.preferences:
            if index in seen:
                game.proof_sources.pop(index,None)
                game.proof_kinds.pop(index,None)
            elif sources.get(index):
                game.proof_sources[index] = sources[index]
                if kinds.get(index) in ("win","tempo"):
                    game.proof_kinds[index] = kinds[index]
            seen.add(index)
        branches = getattr(delta,"branch_sources",())
        branch_kinds = getattr(delta,"branch_kinds",())
        count = len(delta.branch_comparisons)
        for i in range(count):
            source = branches[i] if len(branches)==count else ()
            kind = branch_kinds[i] if source and len(branch_kinds)==count else ""
            game.branch_sources.append(source)
            game.branch_kinds.append(kind if kind in ("win","tempo") else "")
        for attr in ("preferences", "signals", "recoveries", "branch_comparisons"):
            getattr(game, attr).extend(getattr(delta, attr))
        game.examples.extend(delta.examples[:64-len(game.examples)])
        if delta.revoked_estimates:
            game.estimates[:] = [x for x in game.estimates if x[0] not in delta.revoked_estimates]
        game.estimates.extend(delta.estimates)
        for row in delta.foresight:
            if "verified" in row:
                plans[row["revision"]].update(row)
    game.meta_sides = meta.finish(game)
    return game


def dispatch(pool, workers, run, jobs):
    """Play games first. Feed ready comparison blocks to the next free process.

    The parent alone retains the batch results. No policy update or next-batch
    sampling is allowed until every game and its dependent tests have returned.
    """
    started = perf_counter()
    deals = deque()
    for setup, games, weights, reference, budget, save in jobs:
        if reference is not None or not budget.matched or budget.learner_seat is not None:
            raise ValueError("分配复验只适用于同版本自我对弈")
        for j, game in enumerate(games):
            deals.append((setup, game, weights, budget, save and j == 0))
    settings = [(weights, budget) for _, _, weights, budget, _ in deals]
    count = len(deals)
    pending, ready, played, results = {}, [], {}, {}
    deal_work = review_work = longest_deal = longest_review = 0.
    waiting_deal = waiting_review = 0.
    # ProcessPoolExecutor serializes submissions in a separate queue. Stage
    # at most one extra job per worker while the dispatch order is fixed.
    # Never prequeue reviews while a slower deal can release a heavier one.
    limit = workers * 2 if isinstance(pool, ProcessPoolExecutor) else workers
    prefetched = peak_ahead = 0
    queue_and_ipc = 0.
    blocks = 0
    next_game = 0
    while deals or ready or pending:
        while len(pending) < limit and (deals or ready):
            if len(pending) >= workers:
                if not deals and len(played) < count:
                    break
                prefetched += 1
                peak_ahead = max(peak_ahead, len(pending) + 1 - workers)
            submitted = perf_counter()
            if deals:
                i, part = next_game, None
                next_game += 1
                job = deals.popleft()
                future = pool.submit(run, "deal", *job)
            else:
                _, i, part, job = heappop(ready)
                future = pool.submit(run, "review", *job)
            pending[future] = (i, part, submitted)
        # Count only time with no more work ready to submit, in worker-seconds.
        # A slow game can still release new work. After the last game returns
        # an empty slot can only be waiting for another review to finish.
        idle = max(0, workers - len(pending))
        if idle:
            before = perf_counter()
        done, _ = wait(pending, return_when=FIRST_COMPLETED)
        received = perf_counter()
        if idle:
            lost = idle * (received - before)
            if len(played) < count:
                waiting_deal += lost
            else:
                waiting_review += lost
        for future in done:
            i, part, submitted = pending.pop(future)
            duration, value = future.result()
            # Round trip minus actual service time also includes pickling
            # and process startup. It is not time the workers spent idle.
            queue_and_ipc += max(0., received - submitted - duration)
            if part is not None:
                review_work += duration
                longest_review = max(longest_review, duration)
                results[i][part] = value
                continue
            deal_work += duration
            longest_deal = max(longest_deal, duration)
            game, meta, log, name, groups = value
            weights, budget = settings[i]
            played[i] = (game, meta)
            results[i] = [None] * len(groups)
            blocks += len(groups)
            revisions = [row["revision"] for row in game.foresight]
            for j, block in enumerate(groups):
                # Long continuations go first. This changes only queue order.
                cost = sum(game.final["revision"] - q.point.view["revision"]
                           for rows in block for q, *_ in rows)
                job = (log, name, block, budget, revisions, weights)
                heappush(ready, (-cost, i, j, job))
    games = [finish(*played[i], results[i]) for i in range(count)]
    elapsed = perf_counter() - started
    busy = deal_work + review_work
    return games, dict(games=count, blocks=blocks, workers=workers, seconds=round(elapsed, 3),
                       worker_seconds=round(busy, 3), occupancy=round(busy / (elapsed * workers), 4),
                       deal_worker_seconds=round(deal_work, 3), review_worker_seconds=round(review_work, 3),
                       longest_deal_seconds=round(longest_deal, 3), longest_review_seconds=round(longest_review, 3),
                       prefetched_tasks=prefetched, peak_tasks_ahead=peak_ahead,
                       queue_and_ipc_task_seconds=round(queue_and_ipc, 3),
                       idle_before_last_deal_worker_seconds=round(waiting_deal, 3),
                       idle_after_last_deal_worker_seconds=round(waiting_review, 3))
