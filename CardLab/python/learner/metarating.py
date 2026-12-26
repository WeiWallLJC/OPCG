"""Opponent- and turn-adjusted ratings from weighted, decisive games.

Within each connected group, P(starter wins) = sigmoid(s_starter - s_other + b).
Each log-strength and the common first-turn bonus b has a N(0, 1) prior. This
shrinks sparse results and keeps perfect records finite. Groups share no data.
A score of 50 means average log-strength *within this group*. The reference
is an equally weighted mean of the decks, independent of play frequency.

low/high propagate the local Gaussian (Laplace) approximation through both
turn orders, using +/-2.25 standard deviations for each logit before averaging
the endpoints (roughly 95% simultaneous coverage under that approximation).
If the schedule confounds turn order with deck identity, the model can
still produce a prior-dependent point estimate but reports the full 0-100
range for the group. The same applies to decks with only mirror matches.
These are model uncertainty bands, not calibrated confidence guarantees.
They assume comparable pilots and stable, transitive strengths. They cannot
isolate deck strength from AI skill, matchup-specific counters, changing
policies or repeated seeds. The caller supplies weights for correlated games.
"""

from __future__ import annotations

import math
from collections import defaultdict
from collections.abc import Iterable
from numbers import Integral, Real

import numpy as np


Game = tuple[str, str, int, int, float]
Rating = dict[str, int | float]


def _sigmoid(x: np.ndarray) -> np.ndarray:
    return np.exp(-np.logaddexp(0., -x))


def _solve(x: np.ndarray, won: np.ndarray, lost: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Newton fit of the posterior mode, returning its local covariance."""
    beta = np.zeros(x.shape[1])
    prior = np.eye(len(beta))

    def loss(params: np.ndarray) -> float:
        z = x @ params
        return won @ np.logaddexp(0., -z) + lost @ np.logaddexp(0., z) + .5 * (params @ params)

    for _ in range(64):
        z = x @ beta
        p, q = _sigmoid(z), _sigmoid(-z)
        gradient = x.T @ (won * q - lost * p) - beta
        precision = prior + x.T @ (((won + lost) * p * q)[:, None] * x)
        step = np.linalg.solve(precision, gradient)
        if np.max(np.abs(step)) < 1e-8:
            return beta, np.linalg.inv(precision)
        current = loss(beta)
        while loss(beta + step) > current:
            step *= .5
            if np.max(np.abs(step)) < 1e-10:
                return beta, np.linalg.inv(precision)
        beta += step
    raise ArithmeticError("Meta rating optimizer did not converge")


def _fit_group(group: int, names: list[str], neighbors: dict[str, set[str]],
               records: dict[tuple[str, str], list[float]]) -> dict[str, Rating]:
    n = len(names)
    if n == 1:
        return {names[0]: dict(group=group, rating=50., low=0., high=100., effective=0.,
                               opponents=0, rating_first=50., rating_second=50.,
                               first_effective=0., second_effective=0.)}

    # One row per observed (starter, responder) pairing, independent of game count.
    index = {name: i for i, name in enumerate(names)}
    pairs = [(a, b) for a in names for b in sorted(neighbors[a]) if (a, b) in records]
    starter = [index[a] for a, b in pairs]
    other = [index[b] for a, b in pairs]
    won, lost = np.array([records[pair] for pair in pairs]).T
    first_count = np.bincount(starter, won + lost, minlength=n)
    second_count = np.bincount(other, won + lost, minlength=n)

    x = np.zeros((len(pairs), n + 1))
    positions = np.arange(len(pairs))
    x[positions, starter] = 1.
    x[positions, other] = -1.
    x[:, -1] = 1.
    beta, cov = _solve(x, won, lost)

    # Contrast each strength against the group mean. Retain correlations
    # between deck strength and the turn bonus, especially with skewed seats.
    contrast = np.tile(np.eye(n, n + 1), (2, 1))
    contrast[:, :n] -= 1. / n
    contrast[:n, -1] = 1.
    contrast[n:, -1] = -1.
    logits = contrast @ beta
    variance = np.sum((contrast @ cov) * contrast, axis=1)
    radius = 2.25 * np.sqrt(np.maximum(variance, 0.))
    first, second = 100. * _sigmoid(logits).reshape(2, n)
    low = 100. * _sigmoid(logits - radius).reshape(2, n).mean(axis=0)
    high = 100. * _sigmoid(logits + radius).reshape(2, n).mean(axis=0)
    # Connected strength contrasts have rank n-1. A starter column that
    # adds no rank cannot be estimated separately, even with many games.
    if np.linalg.matrix_rank(x) < n:
        low.fill(0.)
        high.fill(100.)
    return {
        name: dict(group=group, rating=float((first[i] + second[i]) / 2.),
                   low=float(low[i]), high=float(high[i]),
                   effective=float(first_count[i] + second_count[i]),
                   opponents=len(neighbors[name]), rating_first=float(first[i]),
                   rating_second=float(second[i]), first_effective=float(first_count[i]),
                   second_effective=float(second_count[i]))
        for i, name in enumerate(names)
    }


def fit(rows: Iterable[Game]) -> dict[str, Rating]:
    """Accept (left_id, right_id, first_seat, winning_seat, weight).

    Seats 0 and 1 designate left and right. Weight is positive, e.g. 1 per
    independent game, .5 per leg of a paired seed, or the summed weight for
    identical outcomes. Exclude draws and unfinished games before calling.
    Mirror games provide no evidence, including for the first-turn bonus.
    Group numbers are local to this fit and assigned in sorted ID order.
    """
    neighbors: dict[str, set[str]] = defaultdict(set)
    records: dict[tuple[str, str], list[float]] = defaultdict(lambda: [0., 0.])
    total = 0.
    for left, right, first, winner, weight in rows:
        if not isinstance(left, str) or not left or not isinstance(right, str) or not right:
            raise ValueError("Deck IDs must be non-empty strings")
        if any(isinstance(s, bool) or not isinstance(s, Integral) or s not in (0, 1)
               for s in (first, winner)):
            raise ValueError("First and winning seat must be 0 or 1")
        if (isinstance(weight, bool) or not isinstance(weight, Real)
                or not math.isfinite(weight) or weight <= 0):
            raise ValueError("Game weight must be finite and positive")
        if left == right:
            neighbors.setdefault(left, set())
            continue
        total += float(weight)
        if not math.isfinite(total):
            raise ValueError("Total weight too large")
        neighbors[left].add(right)
        neighbors[right].add(left)
        pair = (left, right) if first == 0 else (right, left)
        records[pair][int(first != winner)] += float(weight)

    result: dict[str, Rating] = {}
    group = 0
    for seed in sorted(neighbors):
        if seed in result:
            continue
        group += 1
        component = {seed}
        pending = [seed]
        while pending:
            for opponent in neighbors[pending.pop()]:
                if opponent not in component:
                    component.add(opponent)
                    pending.append(opponent)
        result.update(_fit_group(group, sorted(component), neighbors, records))
    return result
