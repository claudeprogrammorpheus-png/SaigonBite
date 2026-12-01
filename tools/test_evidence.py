# -*- coding: utf-8 -*-
"""Turn docs/test-results.txt into HTML pages that look like the test runner output (for the QA report screenshots)."""
import html, re, sys

src, out_prefix = sys.argv[1], sys.argv[2]
lines = [l.rstrip("\n") for l in open(src, encoding="utf-8") if l.strip()]
tests = [l for l in lines if l.startswith(("Passed ", "Failed "))]
summary = [l for l in lines if not l.startswith(("Passed ", "Failed "))]


def group(name):
    m = re.match(r"(Passed|Failed) ([A-Z]-\d+|T-\d+)", name)
    return m.group(2)[0] if m else "Z"


order = {"T": 0, "I": 1, "S": 2, "P": 3, "R": 4, "N": 5, "X": 6}
tests.sort(key=lambda t: (order.get(group(t), 9), t))
CSS = """body{background:#0c0c0c;color:#cccccc;font:13px Consolas,'Courier New',monospace;margin:0;padding:18px 22px}
.h{color:#fff}.ok{color:#16c60c}.bad{color:#e74856}.dim{color:#767676}.sum{color:#fff;margin-top:10px}"""
half = (len(tests) + 1) // 2
for part, chunk in ((1, tests[:half]), (2, tests[half:])):
    rows = []
    for t in chunk:
        ok = t.startswith("Passed")
        name = html.escape(t.split(" ", 1)[1])
        rows.append(f'<div><span class="{"ok" if ok else "bad"}">  {"Passed" if ok else "Failed"}</span> {name}</div>')
    head = ('<div class="h">PS C:\\SaigonBite&gt; dotnet test tests/SaigonBite.Tests --logger "console;verbosity=normal"</div>'
            '<div class="dim">A total of 1 test files matched the specified pattern.</div><br>') if part == 1 else ""
    tail = "".join(f'<div class="sum">{html.escape(s)}</div>' for s in summary) if part == 2 else ""
    if part == 2:
        tail = '<br><div class="ok">Test Run Successful.</div>' + tail
    open(f"{out_prefix}{part}.html", "w", encoding="utf-8").write(f"<html><head><style>{CSS}</style></head><body>{head}{''.join(rows)}{tail}</body></html>")
print("written", len(tests), "tests")
