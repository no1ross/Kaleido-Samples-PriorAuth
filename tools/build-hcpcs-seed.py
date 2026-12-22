import argparse
import hashlib
import io
import json
import re
import zipfile
from pathlib import Path

RELEASE = re.compile(r"HCPC(202[4-7])_(JAN|APR|JUL|OCT)_ANWEB.*\.txt$", re.I)
MONTH = {"JAN": "01", "APR": "04", "JUL": "07", "OCT": "10"}
FIELDS = ("CodeValue", "ShortDescription", "LongDescription", "AddedDate", "ActionEffectiveDate", "TerminationDate", "ActionCode", "ReleaseDate")


def parse_date(value):
    value = value.strip()
    if not value:
        return None
    if not re.fullmatch(r"\d{8}", value):
        raise ValueError(f"Invalid HCPCS date: {value!r}")
    from datetime import date
    return date.fromisoformat(f"{value[:4]}-{value[4:6]}-{value[6:]}").isoformat()


def parse_release(data, release):
    records = []
    current = None
    previous_sequence = 0
    for line_number, line in enumerate(data.splitlines(), 1):
        if not line.strip():
            continue
        if len(line) < 11:
            raise ValueError(f"{release}:{line_number}: short record")
        record_type = line[10:11]
        if record_type in (b"7", b"8"):
            current = None
            continue
        if record_type not in (b"3", b"4"):
            raise ValueError(f"{release}:{line_number}: unknown record type {record_type!r}")
        code = line[:5].decode("ascii").strip()
        sequence = int(line[5:10])
        if record_type == b"3":
            if len(line) < 293 or not re.fullmatch(r"[A-Z][0-9]{4}", code):
                raise ValueError(f"{release}:{line_number}: invalid procedure record {code!r}")
            current = {
                "CodeValue": code,
                "ShortDescription": line[91:119].decode("cp1252").strip(),
                "LongDescription": line[11:91].decode("cp1252").rstrip(),
                "AddedDate": parse_date(line[268:276].decode("ascii")),
                "ActionEffectiveDate": parse_date(line[276:284].decode("ascii")),
                "TerminationDate": parse_date(line[284:292].decode("ascii")),
                "ActionCode": line[292:293].decode("ascii"),
                "ReleaseDate": release,
            }
            if current["AddedDate"] is None or current["ActionEffectiveDate"] is None:
                raise ValueError(f"{release}:{line_number}: missing date")
            records.append(current)
        elif current is None or current["CodeValue"] != code or sequence <= previous_sequence:
            raise ValueError(f"{release}:{line_number}: orphan or unordered continuation {code!r}")
        else:
            current["LongDescription"] += " " + line[11:91].decode("cp1252").strip()
        previous_sequence = sequence
    if len(records) != len({r["CodeValue"] for r in records}):
        raise ValueError(f"{release}: duplicate procedure code")
    return records


def build(source, output):
    releases = {}
    for archive in source.glob("*.zip"):
        with zipfile.ZipFile(archive) as package:
            members = [(m, RELEASE.search(Path(m).name)) for m in package.namelist()]
            matches = [(m, match) for m, match in members if match]
            if len(matches) != 1:
                raise ValueError(f"{archive}: expected one ANWEB text member")
            member, match = matches[0]
            release = f"{match[1]}-{MONTH[match[2].upper()]}-01"
            if release in releases:
                raise ValueError(f"Duplicate release: {release}")
            rows = parse_release(package.read(member), release)
            releases[release] = (rows, archive.name, hashlib.sha256(archive.read_bytes()).hexdigest())
    expected = [f"{year}-{month}-01" for year in range(2024, 2028) for month in ("01", "04", "07", "10") if year < 2027 or month == "01"]
    if sorted(releases) != expected:
        raise ValueError(f"Missing or unexpected releases: {sorted(releases)}")
    manifest = {"SchemaVersion": 1, "Releases": [{"ReleaseDate": date, "SourceArchive": releases[date][1], "Sha256": releases[date][2], "ProcedureCount": len(releases[date][0])} for date in expected]}
    rows = io.StringIO()
    for release in expected:
        for record in sorted(releases[release][0], key=lambda r: r["CodeValue"]):
            rows.write(json.dumps({field: record[field] for field in FIELDS}, ensure_ascii=False, separators=(",", ":")) + "\n")
    with zipfile.ZipFile(output, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as package:
        for name, content in (("manifest.json", json.dumps(manifest, indent=2) + "\n"), ("procedures.jsonl", rows.getvalue())):
            item = zipfile.ZipInfo(name, date_time=(2024, 1, 1, 0, 0, 0))
            item.compress_type = zipfile.ZIP_DEFLATED
            package.writestr(item, content.encode("utf-8"), compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    print(f"{len(expected)} releases, {sum(len(releases[date][0]) for date in expected)} procedure snapshots, {output.stat().st_size} compressed bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    build(args.source, args.output)
