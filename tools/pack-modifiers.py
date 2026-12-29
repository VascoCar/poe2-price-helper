#!/usr/bin/env python3
"""Makes data/modifiers.tsv from Exiled Exchange 2's stats.ndjson (dataParser/output/en, MIT).

Usage: pack-modifiers.py stats.ndjson data/modifiers.tsv
One line per wording: wording, value when the wording has no number, flags (n: counts as negative,
i: the trade site turns the sign), better (1 more, -1 less, 0 neither), then the trade site's
numbers for explicit, fractured and desecrated modifiers.
"""
import json
import sys

KINDS = ("explicit", "fractured", "desecrated")
lines = set()
for raw in open(sys.argv[1], encoding="utf-8"):
    stat = json.loads(raw)
    ids = stat["trade"].get("ids") or {}
    if not any(kind in ids for kind in KINDS):
        continue
    choice = stat["trade"].get("option")
    for m in stat["matchers"]:
        end = f"|{m['value']}" if choice else ""
        flags = ("n" if m.get("negate") else "") + ("i" if stat["trade"].get("inverted") else "")
        fields = [m["string"].replace("\n", "\\n"), "" if choice else str(m.get("value", "")), flags, str(stat["better"])]
        fields += [",".join(i.split(".", 1)[1] + end for i in ids.get(kind, [])) for kind in KINDS]
        assert not any("\t" in f for f in fields)
        lines.add("\t".join(fields))
with open(sys.argv[2], "w", encoding="utf-8", newline="\n") as out:
    out.write("\n".join(sorted(lines)) + "\n")
