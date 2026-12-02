"""Step 1 of brief 32's measurement: from the running app's /api/tracks?filter=All (saved as JSON),
write each row's tempo (tempo.json) and the sample path of each warp (paths.json) for bars/."""
import json, sys

rows = json.load(open(sys.argv[1], encoding="utf-8"))["rows"]
tempo, paths = [], []
for r in rows:
    b = r.get("bpm")
    if not b:
        continue
    w = b.get("warp")
    tempo.append(dict(title=r["title"], src=b["source"], value=b["value"], shape=w["shape"] if w else None,
                      wins=[x["bpm"] for x in w["windows"]] if w else None))
    if b["source"] == "Warp":
        match = [s for s in r["samples"] if s.get("tempo") and abs(s["tempo"]["bpm"] - w["bpm"]) < 1e-6]
        if match:
            paths.append(dict(title=r["title"], path=match[0]["path"]))
json.dump(tempo, open(sys.argv[2], "w", encoding="utf-8"))
json.dump(paths, open(sys.argv[3], "w", encoding="utf-8"), ensure_ascii=False)
print(len(tempo), "rows,", len(paths), "warps")
