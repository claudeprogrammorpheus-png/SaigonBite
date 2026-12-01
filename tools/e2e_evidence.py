# -*- coding: utf-8 -*-
"""Turn docs/e2e-results.txt into a console-style HTML page (screenshot for the QA report)."""
import html, sys

src, out = sys.argv[1], sys.argv[2]
lines = [l.rstrip("\n") for l in open(src, encoding="utf-8") if l.strip()]
CSS = """body{background:#0c0c0c;color:#cccccc;font:12.5px Consolas,'Courier New',monospace;margin:0;padding:16px 20px}
.h{color:#fff}.ok{color:#16c60c}.bad{color:#e74856}.dim{color:#767676}.sum{color:#fff;margin-top:8px}"""
rows = ['<div class="h">PS C:\SaigonBite&gt; python tools/e2e_check.py snapshots</div>'
        '<div class="dim">Target: http://localhost:5080 (fresh demo database)</div><br>']
for l in lines:
    if l.startswith(("PASS", "FAIL")):
        ok = l.startswith("PASS")
        name, _, det = l[5:].partition("  [")
        rows.append(f'<div><span class="{"ok" if ok else "bad"}">{"PASS" if ok else "FAIL"}</span> {html.escape(name)}'
                    + (f' <span class="dim">[{html.escape(det)}</span>' if det else "") + "</div>")
    else:
        rows.append(f'<br><div class="sum">{html.escape(l)}</div>')
open(out, "w", encoding="utf-8").write(f"<html><head><style>{CSS}</style></head><body>{''.join(rows)}</body></html>")
