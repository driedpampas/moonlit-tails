"""Shared rules for Moonlit Tails reaction lines: which characters and tags exist, and which generated lines to throw away.
Used by the gateway (live lines) and make_bank.py (the line bank shipped inside the game)."""
import os, re

HERE = os.path.dirname(os.path.abspath(__file__))
CHARS = ["Cloudy", "Ember", "Sabre", "Vex", "Razor", "Sniper", "Haon", "Hajun", "Apollo", "Valor"]
TAGS = [t.strip() for t in open(os.path.join(HERE, "tags.txt"), encoding="utf-8") if t.strip()]
TAG_SET = set(TAGS)

MAX_WORDS = 18
BAD_CHARS = re.compile(r"[<>_*#{}\[\]|\\]")
OWN_HEAD = re.compile(r"your own|yourself|you'?re patting your|you patted your|patting your head|patted your head|"
                      r"booped your|boop(ing)? your|your (own )?nose|on your head|your head", re.I)
AXIS = {"bitter": r"bitter", "sweet": r"sweet|sugary", "sour": r"sour|tart"}
# a "too X" tag must not ask for more X; a "not X" tag must not complain it is too X
MORE = "(more|extra|needs|need|could use|want)\\s+(a\\s+)?(bit\\s+|little\\s+|touch\\s+|hint\\s+)?(more\\s+)?(of\\s+)?"


def problem(character, tag, line):
    """Returns why a line is unusable, or None if it's fine."""
    s = (line or "").strip()
    if not s:
        return "empty"
    words = len(s.split())
    if words > MAX_WORDS:
        return f"{words} words"
    if BAD_CHARS.search(s):
        return "markup"
    if any(ord(ch) > 0x2000 and ch not in "’‘“”…—–" for ch in s):
        return "emoji or odd symbol"
    if len(s) > 1 and s[0] in "\"'“" and s[-1] in "\"'”":
        return "quoted"
    for other in CHARS:
        if other != character and re.search(r"\b" + other + r"\b", s):
            return f"names {other}"
    if tag in ("headpat", "boop") and OWN_HEAD.search(s):
        return "own head/nose"
    m = re.match(r"(too|not)_(bitter|sweet|sour)_", tag)
    if m:
        kind, axis = m.groups()
        words_re = AXIS[axis]
        if kind == "too" and re.search(MORE + "(" + words_re + ")", s, re.I):
            return f"asks for more {axis}"
        if kind == "too" and re.search(r"not (\w+ )?(" + words_re + r")( enough)?\b", s, re.I):
            return f"says not {axis}"
        if kind == "not" and re.search(r"\b(too|so|very|really|overly)\s+(" + words_re + r")\b", s, re.I):
            return f"says too {axis}"
    return None


def clean(s):
    return re.sub(r"\s+", " ", (s or "").strip())
