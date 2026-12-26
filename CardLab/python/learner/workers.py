"""Isolated engines use a frozen policy per batch. Only the parent changes weights."""
from __future__ import annotations

import atexit
import gc
from concurrent.futures import ProcessPoolExecutor
from contextlib import contextmanager
from functools import partial
import multiprocessing
from time import perf_counter

import torch

from cardlab import Client, BatchError
from .model import Network, infer
from .arena import play

_client = None


def _init():
    global _client, _model, _ref
    torch.set_num_threads(1)
    _model, _ref = Network(), Network()
    _client = Client(timeout=90)
    atexit.register(_client.close)


def _work(job):
    if isinstance(job, dict):
        if job.get("op")=="revisit":
            from .revisit import replay_group
            _model.load_state_dict(job["model"])
            return replay_group(_client,job["setup"],job["examples"],_model,job["budget"])
        from .paired import sample
        return sample(_client, **job)
    setup, episodes, weights, base, budget, save = job
    _model.load_state_dict(weights)
    _model.eval()
    if base is not None:
        _ref.load_state_dict(base)
        _ref.eval()
    try:
        return play(_client, setup, episodes, partial(infer, _model),
                    reference=None if base is None else partial(infer, _ref),
                    budget=budget, save_first=save)
    except BatchError as exc:
        raise RuntimeError({i:str(err) for i, err in exc.failures.items()}) from exc


def _part(kind, *args):
    from .distributed import deal, review
    start = perf_counter()
    predict = partial(infer, _model)
    # Only isolated pool processes enter this path. Thousands of short-lived
    # JSON snapshots per deal otherwise trigger scans of still-live branches.
    # Reference counting stays active. Collect cycles at the task boundary,
    # including after failures, before taking another game or review.
    collect = gc.isenabled()
    if collect:
        gc.disable()
    try:
        if kind == "deal":
            setup, episode, weights, budget, save = args
            _model.load_state_dict(weights)
            _model.eval()
            value = deal(_client, predict, setup, episode, budget, save)
        elif kind == "review":
            *inputs, weights = args
            _model.load_state_dict(weights)
            _model.eval()
            value = review(_client, predict, *inputs)
        else:
            raise ValueError("未知并行任务")
    except BatchError as exc:
        raise RuntimeError({i:str(err) for i, err in exc.failures.items()}) from exc
    finally:
        if collect:
            gc.enable()
            gc.collect(0)
    return perf_counter() - start, value


class _Pool:
    def __init__(self, pool, count):
        self.pool, self.count = pool, count
        self.last_batch = None

    def __call__(self, jobs):
        return self.pool.map(_work, jobs)

    def selfplay(self, jobs):
        from .distributed import dispatch
        self.last_batch = None
        games, self.last_batch = dispatch(self.pool, self.count, _part, jobs)
        return games


@contextmanager
def workers(count):
    if count == 1:
        _init()
        try:
            yield lambda jobs: map(_work, jobs)
        finally:
            _client.close()
        return
    with ProcessPoolExecutor(max_workers=count, initializer=_init,
                             mp_context=multiprocessing.get_context("spawn")) as pool:
        yield _Pool(pool, count)
