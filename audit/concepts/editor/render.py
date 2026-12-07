"""Render every editing pane concept and state with headless Chrome, measure the layouts and run the interaction checks."""
import html, json, pathlib, re, subprocess, tempfile

here = pathlib.Path(__file__).resolve().parent
chrome = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
out = here / "renders"
out.mkdir(exist_ok=True)
jobs = [(c, s, *((1366, 720) if s == "small" else (1920, 1032)), "dark") for c in "ABC" for s in ("default", "active", "advanced", "small")]
jobs += [(c, "active", 1920, 1032, "light") for c in "ABC"]


def read(page, name):
    found = re.search(rf'data-{name}="(.*?)"', page)
    if not found:
        raise SystemExit(f"data-{name} missing: the page script stopped early")
    return json.loads(html.unescape(found.group(1)))


with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    def run(w, h, *args):
        command = [chrome, "--headless", "--disable-gpu", "--no-first-run", f"--user-data-dir={profile}", f"--window-size={w},{h}", *args]
        return subprocess.run(command, check=True, capture_output=True, timeout=60).stdout.decode("utf-8", "replace")

    rows = []
    for c, s, w, h, theme in jobs:
        url = f"{(here / 'index.html').as_uri()}?c={c}&s={s}&theme={theme}&measure"
        run(w, h, f"--screenshot={out / f'{c}_{s}_{w}x{h}_{theme}.png'}", url)
        # Screenshots use the full size, but --dump-dom loses the window frame, so add it back.
        row = read(run(w + 16, h + 95, "--dump-dom", url), "measure") | {"theme": theme}
        assert (row["w"], row["h"]) == (w, h), row
        rows.append(row)
        print(row)
    (here / "measurements.json").write_text(json.dumps(rows, indent=1))

    failed = False
    for c in "ABC":
        for w, h in ((1920, 1032), (1366, 720)):
            result = read(run(w + 16, h + 95, "--dump-dom", f"{(here / 'index.html').as_uri()}?c={c}&test"), "test")
            print(w, h, result)
            failed |= bool(result["fails"])
raise SystemExit(failed)
