import json, glob, xml.etree.ElementTree as ET
for path in glob.glob("coverage/**/*.trx", recursive=True):
    root = ET.parse(path).getroot()
    for node in root.iter():
        if node.tag.endswith("UnitTestResult") and node.get("outcome") == "Failed":
            name = node.get("testName")
            if "HealthCheckResponseWriter" not in name:
                continue
            out = node.find(".//{*}Output")
            print("TEST:", name)
            if out is not None:
                for child in out.iter():
                    if child.text and child.text.strip():
                        print(f"--- {child.tag.split('}')[-1]} ---")
                        print(child.text.strip()[:2500])
