"""判定表(DT)の条件の組に、漏れと重複がないことを検査する。

条件の列が取りうる値を決め、すべての組を列挙して、当てはまる行がちょうど 1 つであることを確かめる。
"""

from __future__ import annotations

from itertools import combinations, product
from math import prod

from .decisions import Row, parse_decision_tables_with_headers
from .definitions import parse_state_definitions, parse_value_sets

ANY = "-"
SEPARATOR = "・"
RESULT_HEADER = "結果"
STATE_HEADER = "状態"
# 片方しか書かれていなくても、もう片方の行の漏れを検出できる値の組
PAIRS = ({"Y", "N"}, {"あり", "なし"})
MAX_COMBINATIONS = 100_000
MAX_REPORTED = 5


def _condition_count(headers: list[str]) -> int:
    """「結果」の列より左が条件。「結果」がない表は、最後の列だけが結果。"""
    return headers.index(RESULT_HEADER) if RESULT_HEADER in headers else len(headers) - 1


def _values(cell: str) -> list[str]:
    return [value.strip() for value in cell.split(SEPARATOR)]


def _domain(cells: list[str], defined: list[str] | None) -> list[str]:
    """列が取りうる値。定義がなければ、表に書かれた値だけとみなす。"""
    if defined:
        return defined
    written = list(dict.fromkeys(value for cell in cells if cell != ANY for value in _values(cell)))
    for pair in PAIRS:
        if written and set(written) <= pair:
            return sorted(pair, reverse=True)
    return written or [ANY]


def _check_table(dt_id: str, headers: list[str], rows: list[Row], defined: dict[str, list[str]]) -> list[str]:
    count = _condition_count(headers)
    if count < 1:
        return [f"判定表に条件の列がありません: {dt_id}"]
    messages: list[str] = []
    domains = [_domain([row[i] for row in rows], defined.get(headers[i])) for i in range(count)]
    matches = [
        [set(domains[i]) if row[i] == ANY else set(_values(row[i])) for i in range(count)] for row in rows
    ]
    for i, values in enumerate(domains):
        unknown = sorted({value for match in matches for value in match[i]} - set(values))
        messages.extend(f"判定表の条件の値が、{headers[i]} の定義にありません: {dt_id} {value}" for value in unknown)

    for (first, a), (second, b) in combinations(enumerate(matches), 2):
        if all(x & y for x, y in zip(a, b)):
            same = rows[first][count:] == rows[second][count:]
            problem = "同じ条件に複数の行が当てはまります" if same else "同じ条件に、結果の異なる行が当てはまります"
            messages.append(f"判定表の{problem}: {dt_id} 「{' | '.join(rows[first])}」と「{' | '.join(rows[second])}」")

    if (total := prod(len(values) for values in domains)) > MAX_COMBINATIONS:
        return [*messages, f"判定表の条件の組が多すぎて、漏れを検査できません。表を分けてください: {dt_id} ({total} 通り)"]
    missing = [
        combination
        for combination in product(*domains)
        if not any(all(value in cell for value, cell in zip(combination, match)) for match in matches)
    ]
    messages.extend(
        f"判定表に当てはまる行がない条件があります: {dt_id} "
        + "、".join(f"{header}={value}" for header, value in zip(headers, combination))
        for combination in missing[:MAX_REPORTED]
    )
    if len(missing) > MAX_REPORTED:
        messages.append(f"判定表に当てはまる行がない条件が、ほかに {len(missing) - MAX_REPORTED} 件あります: {dt_id}")
    return messages


def check_decision_coverage(text: str) -> list[str]:
    """塊の設計書の判定表をすべて検査し、問題のメッセージを返す。"""
    defined = {value_set.name: [v.name for v in value_set.values] for value_set in parse_value_sets(text)}
    defined[STATE_HEADER] = [state.name for state in parse_state_definitions(text)]
    return [
        message
        for dt_id, (headers, rows) in parse_decision_tables_with_headers(text).items()
        if rows
        for message in _check_table(dt_id, headers, rows, defined)
    ]
