"""Räknar gröna tester per övning och skriver en kort rad som läraren kan läsa.

Exempel på utskrift:  23/35 01:5/5 02:4/4 03:6/6 04:8/12 05:bygg 06:0/3 07:0/2

Raden sätts som en status ("progression") på commiten, så att lärarpanelen kan
se hur långt eleven har kommit utan att ladda ner någon kod. "bygg" betyder att
övningen inte gick att kompilera, så inga tester kunde köras.
"""
import glob
import os
import re
import sys
import xml.etree.ElementTree as ET

mapp = sys.argv[1] if len(sys.argv) > 1 else "testresultat"
rot = sys.argv[2] if len(sys.argv) > 2 else "."

# Övningarna som har tester, t.ex. "01" för 01-grunder/Grunder.Tests
ovningar = sorted({os.path.basename(os.path.dirname(os.path.dirname(f)))[:2]
                   for f in glob.glob(os.path.join(rot, "[0-9][0-9]-*", "*.Tests", "*.Tests.csproj"))})

per_ovning = {nr: [0, 0] for nr in ovningar}
for fil in glob.glob(os.path.join(mapp, "**", "*.trx"), recursive=True):
    for element in ET.parse(fil).iter():
        if element.tag.endswith("UnitTestResult"):
            traff = re.match(r"\s*(\d+)", element.get("testName", ""))
            if not traff:
                continue
            nr = traff.group(1).zfill(2)
            godkand, totalt = per_ovning.setdefault(nr, [0, 0])
            per_ovning[nr] = [godkand + (element.get("outcome") == "Passed"), totalt + 1]

godkanda = sum(g for g, t in per_ovning.values())
totalt = sum(t for g, t in per_ovning.values())
delar = [f"{nr}:{g}/{t}" if t else f"{nr}:bygg" for nr, (g, t) in sorted(per_ovning.items())]
print(f"{godkanda}/{totalt} " + " ".join(delar))
