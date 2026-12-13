"""带约束的 DTW（动态时间规整），用来对齐"同一个动作但快慢/时长不同"的两段骨架。"""

import numpy as np


def _cost_matrix(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    """逐帧距离：每个关节欧氏距离的平均值（单位：躯干长的倍数）。"""
    diff = a[:, None, :, :] - b[None, :, :, :]
    d = np.linalg.norm(diff, axis=3).mean(axis=2)
    return d


def dtw(a: np.ndarray, b: np.ndarray, band_ratio: float = 0.25):
    """返回 (累计代价, 路径)。a/b 形状 (T, J, 3)，J 关节数。

    路径是 [(i, j), ...]，可直接用来把 b 的帧按 a 的节奏取出来。
    """
    a = np.asarray(a, dtype=np.float64)
    b = np.asarray(b, dtype=np.float64)
    cost = _cost_matrix(a, b)
    n, m = cost.shape

    band = max(int(round(band_ratio * max(n, m))), abs(n - m) + 1)
    inf = np.inf
    acc = np.full((n + 1, m + 1), inf)
    acc[0, 0] = 0.0
    back = np.zeros((n, m), dtype=np.int8)  # 0 斜, 1 上, 2 左

    for i in range(1, n + 1):
        j_lo = max(1, i - band)
        j_hi = min(m, i + band)
        for j in range(j_lo, j_hi + 1):
            diag = acc[i - 1, j - 1]
            up = acc[i - 1, j]
            left = acc[i, j - 1]
            best = diag
            step = 0
            if up < best:
                best, step = up, 1
            if left < best:
                best, step = left, 2
            acc[i, j] = cost[i - 1, j - 1] + best
            back[i - 1, j - 1] = step

    i, j = n, m
    path = []
    while i > 0 and j > 0:
        path.append((i - 1, j - 1))
        step = back[i - 1, j - 1]
        if step == 0:
            i, j = i - 1, j - 1
        elif step == 1:
            i -= 1
        else:
            j -= 1
    path.reverse()
    # 归一化到路径长度上，得到"平均每帧错多少"
    return float(acc[n, m] / max(len(path), 1)), path


def warp_like(template: np.ndarray, path) -> np.ndarray:
    """按 DTW 路径把模板重采样成被比对序列的长度（逐帧一一对应）。

    路径单调且覆盖两侧所有帧；某一帧被匹配到多个模板帧时取平均。
    """
    n_live = path[-1][1] + 1
    acc = np.zeros((n_live, template.shape[1], 3), dtype=np.float64)
    cnt = np.zeros(n_live, dtype=np.float64)
    for i, j in path:
        acc[j] += template[i]
        cnt[j] += 1
    return acc / np.maximum(cnt, 1)[:, None, None]
