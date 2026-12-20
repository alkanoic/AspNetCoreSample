"""DocSync: SSOT 設計書の展開と整合性検査。"""

from .parser import (
    AggregateDoc,
    CompositionTable,
    Marker,
    Operation,
    ParseError,
    ScreenDoc,
    get_section,
    load_docs,
    parse_aggregate,
    parse_screen,
)
from .checks import Issue, check_docs, check_code_root, check_er, expand_screen

__all__ = [
    "AggregateDoc",
    "CompositionTable",
    "Issue",
    "Marker",
    "Operation",
    "ParseError",
    "ScreenDoc",
    "check_code_root",
    "check_docs",
    "check_er",
    "expand_screen",
    "get_section",
    "load_docs",
    "parse_aggregate",
    "parse_screen",
]
