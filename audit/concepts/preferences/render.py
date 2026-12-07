"""Render the Settings and Customisation concepts, measure them and run the checks."""
import html, json, pathlib, re, subprocess, tempfile, urllib.parse

here = pathlib.Path(__file__).resolve().parent
chrome = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
out = here / "renders"
out.mkdir(exist_ok=True)
sizes = ((1920, 1032), (1366, 720), (960, 1032))
jobs = [(c, p, "", w, h, "") for c in "ABC" for p in ("settings", "custom") for w, h in sizes]
jobs += [("A", "custom", "indicator", 1920, 1032, ""), ("A", "custom", "pet", 1920, 1032, "Tidal"), ("A", "settings", "audio", 1920, 1032, "Daylight"),
         ("B", "custom", "", 1920, 1032, "Daylight"), ("C", "custom", "", 1920, 1032, "Daylight")]


def read(page, name):
    found = re.search(rf'data-{name}="(.*?)"', page)
    if not found:
        raise SystemExit(f"data-{name} missing: the page script stopped early")
    return json.loads(html.unescape(found.group(1)))


failed = False
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    def run(w, h, *args):
        command = [chrome, "--headless", "--disable-gpu", "--no-first-run", f"--user-data-dir={profile}", f"--window-size={w},{h}", *args]
        return subprocess.run(command, check=True, capture_output=True, timeout=60).stdout.decode("utf-8", "replace")

    base, rows = (here / "index.html").as_uri(), []
    for c, p, sec, w, h, theme in jobs:
        query = {"c": c, "p": p, "measure": ""} | ({"sec": sec} if sec else {}) | ({"theme": theme} if theme else {})
        url = base + "?" + urllib.parse.urlencode(query)
        name = "_".join(x for x in (c, p, sec, f"{w}x{h}", theme) if x)
        run(w, h, f"--screenshot={out / (name + '.png')}", url)
        # --dump-dom loses the window frame, so add it back.
        row = read(run(w + 16, h + 95, "--dump-dom", url), "measure") | {"name": name}
        assert (row["w"], row["h"]) == (w, h), row
        rows.append(row)
        failed |= bool(row["clipped"])
        print(name, row["visible"], row["content"], row["clipped"])
    (here / "measurements.json").write_text(json.dumps(rows, indent=1))
    for c in "ABC":
        for w, h in sizes:
            result = read(run(w + 16, h + 95, "--dump-dom", f"{base}?c={c}&test"), "test")
            failed |= bool(result["fails"])
            print(result)
raise SystemExit(failed)
