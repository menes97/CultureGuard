"""Exercise an installed CultureGuard tool from within real .NET test methods."""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile

adapters = {
    "Xunit": ("[Fact]", {"xunit": "2.9.3", "xunit.runner.visualstudio": "2.8.2"}),
    "NUnit.Framework": ("[Test]", {"NUnit": "4.3.2", "NUnit3TestAdapter": "5.0.0"}),
    "Microsoft.VisualStudio.TestTools.UnitTesting": (
        "[TestMethod]", {"MSTest.TestFramework": "4.0.2", "MSTest.TestAdapter": "4.0.2"}
    ),
}
cultures = ["en-US", "tr-TR", "de-DE", "ar-SA", "th-TH"]


def check(tool, ns, attribute, deps, path):
    path.mkdir()
    project = path / "Probe.csproj"
    packages = {"Microsoft.NET.Test.Sdk": "17.14.1", **deps}
    refs = "\n".join(f'<PackageReference Include="{k}" Version="{v}" />' for k, v in packages.items())
    project.write_text(f"""<Project Sdk="Microsoft.NET.Sdk">
    <PropertyGroup>
        <TargetFrameworks>net8.0;net10.0</TargetFrameworks>
        <IsTestProject>true</IsTestProject>
    </PropertyGroup>
    <ItemGroup>{refs}</ItemGroup>
</Project>""")
    fixture = "[TestClass]" if "TestTools" in ns else ""
    (path / "Probe.cs").write_text(f"""
using System;
using System.Globalization;
using System.IO;
using {ns};

{fixture}
public class Probe
{{
    {attribute}
    public void FileCasing()
    {{
        File.AppendAllText(Environment.GetEnvironmentVariable("CG_TEST_LOG"),
            CultureInfo.CurrentCulture.Name + "/" + CultureInfo.CurrentUICulture.Name + Environment.NewLine);
        if ("file".ToUpper() != "FILE") throw new Exception("Case changed");
    }}
}}
""")
    subprocess.run(["dotnet", "build", str(project), "-v:q"], check=True, cwd=path)
    if not tool:
        return
    for tfm in ("net8.0", "net10.0"):
        print(ns, tfm, flush=True)
        log = path / (tfm + ".log")
        report = path / (tfm + ".json")
        log.unlink(missing_ok=True)
        report.unlink(missing_ok=True)
        result = subprocess.run([tool, str(project), "--no-build", "--framework", tfm,
                                 "--json", str(report)], cwd=path, env=dict(os.environ, CG_TEST_LOG=str(log)))
        observed = log.read_text().splitlines() if log.exists() else []
        print("Inside test:", observed, flush=True)
        expected = [f"{c}/{c}" for c in cultures]
        if result.returncode != 1 or sorted(observed) != sorted(expected * 2):
            raise RuntimeError(f"Expected a confirmed finding and two observations per culture, got {observed}")
        tests = json.loads(report.read_bytes())["tests"]
        if len(tests) != 1 or tests[0]["category"] != "CultureDependent" or tests[0]["failingCultures"] != ["tr-TR"]:
            raise RuntimeError("Unexpected comparison results")


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(prefix="culture guard ") as temp:
        for i, (ns, args) in enumerate(adapters.items()):
            check(str(Path(sys.argv[1]).resolve()), ns, *args, Path(temp) / str(i))
