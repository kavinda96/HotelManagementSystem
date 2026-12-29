"""Check literal UI lookups and report possible untranslated Razor text for review."""
import json
from pathlib import Path
import re
import sys

root = Path(__file__).resolve().parent
app = root.parent / "RazorPagesMovie"
labels = json.loads((app / "Languages/si.json").read_text(encoding="utf-8"))
views = [*app.glob("Pages/**/*.cshtml"), *app.glob("Areas/Identity/Pages/**/*.cshtml")]
keys = set()
for path in [*views, *root.glob("*.tsx"), *root.glob("*.ts"), *(app / "wwwroot/js").glob("*.js")]:
    source = path.read_text(encoding="utf-8")
    keys.update(re.findall(r"""(?:DeskText\[|\bui\()["']([^"'\n]+)["'][\])]""", source))
    if "--review" in sys.argv and path in views:
        markup = re.sub(r"<(script|style)\b.*?</\1>", "", source, flags=re.S | re.I)
        for text in re.findall(r"<(?:h[1-6]|p|th|label|button|option|summary|a|strong|small|legend)\b[^<>]*>\s*([A-Za-z][^<>@{}\n]+)<", markup):
            print(path.relative_to(app), text.strip())
print(f"{len(labels)} entries, {len(keys)} literal lookups")
missing = sorted(key for key in keys if not labels.get(key, "").strip())
if missing:
    sys.exit(f"Missing Sinhala labels: {missing}")
