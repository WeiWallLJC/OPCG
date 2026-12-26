"""Advance the two subjects independently on a quiz; keep the final exam sealed."""
from __future__ import annotations

import random
import torch
from .drills import TASKS, TITLES, assess, fit_step

# Agreement on resolved action pairs, *not* win probabilities. Different noise
# floors: lethal includes matched sampled continuations, defense is mostly exact.
BARS = {"lethal": (.76, .67, .60), "defense": (.88, .78, .74)}
MINIMUM = 24


def grade(task, progress, scores):
    level = progress[task]
    for earlier in range(1, level+1):
        row = scores[task, earlier]
        if row["n"] < MINIMUM or row["after"] < BARS[task][earlier-1]:
            return earlier
    return min(level + 1, 4)


def draw(practice, levels, n, rng):
    rows = []
    for task in TASKS:
        stage = levels[task]
        passed = min(3, stage-1)
        for _ in range(n//len(TASKS)):
            review = passed and (stage == 4 or rng.random() < .25)
            level = rng.randint(1, passed) if review else stage
            group = practice.groups[task, level]
            if not group:
                raise ValueError("练习场景不足，请增加出题局数")
            rows.append(rng.choice(group))
    return rows


def curriculum(head, practice, quiz, args, resume, save):
    if practice.split != "practice" or quiz.split != "quiz" or practice.seeds & quiz.seeds:
        raise ValueError("练习和晋级小测必须使用独立的原始对局")
    rng = random.Random(args.seed)
    levels = dict.fromkeys(TASKS, 1)
    logs = []
    opt = torch.optim.AdamW(head.parameters(), lr=.003, weight_decay=.005)
    if resume:
        head.load_state_dict(resume["head"])
        opt.load_state_dict(resume["optimizer"])
        rng.setstate(resume["rng"])
        levels, logs = resume["levels"], resume["logs"]
    for step in range(len(logs)+1, args.rounds+1):
        if all(n == 4 for n in levels.values()):
            break
        losses = [fit_step(head, opt, draw(practice, levels, 96, rng)) for _ in range(args.steps)]
        scores = {(task, i):assess(head, quiz.groups[task, i])
                  for task in TASKS for i in range(1, min(levels[task], 3)+1)}
        # Check earlier grades again so a shared-head update cannot silently
        # erase an already passed subject.
        upcoming = {t:grade(t, {t:min(levels[t], 3)}, scores) for t in TASKS}
        progress = {f"{k}-{i}":v for (k, i), v in scores.items()}
        logs.append(dict(step=step, levels=levels, next=upcoming, scores=progress,
                         loss=sum(losses)/len(losses)))
        status = []
        for task in TASKS:
            tier = min(levels[task], 3)
            mark = scores[task, tier].get("after", 0)
            result = "通过" if upcoming[task] == 4 else f"下一轮练第 {upcoming[task]} 级"
            status.append(f"{TITLES[task]} {tier} 级 {mark:.1%}，{result}")
        print(f"第 {step} 轮小测　"+"　".join(status), flush=True)
        levels = upcoming
        save(dict(head=head.state_dict(), optimizer=opt.state_dict(), levels=levels,
                  logs=logs, rng=rng.getstate()))
    return logs
