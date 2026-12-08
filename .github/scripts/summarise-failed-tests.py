#!/usr/bin/env python3
"""Print failing xUnit results from TRX reports (one line per test + first message line)."""
import glob
import sys
import xml.etree.ElementTree as ET


def main() -> int:
    failed = 0
    for path in sorted(glob.glob("coverage/**/*.trx", recursive=True)):
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError as exc:
            print(f"(could not parse {path}: {exc})")
            continue
        for node in root.iter():
            if node.tag.endswith("UnitTestResult") and node.get("outcome") == "Failed":
                failed += 1
                print(f"{node.get('testName')}  [{node.get('duration')}]")
                message = node.find(".//{*}Message")
                if message is not None and message.text:
                    first = message.text.strip().splitlines()[0]
                    print(f"    {first[:300]}")
    print(f"\n{failed} test(s) failed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
