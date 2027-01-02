#!/usr/bin/env -S dotnet run
#:property PublishAot=false
// Every file made from the code for the docs is what the code says now: the pages, the colours of their code, the package readmes.
//   dotnet run scripts/docs.cs              makes them again
//   dotnet run scripts/docs.cs -- --check   writes nothing and fails on a file that is not what the code says (the gate; the daily follower runs it after its changes)
using System.Diagnostics;

var check = args.Contains("--check");
string[][] steps =
[
    ["scripts/docs/pages.cs", "--", "artifacts/docs"],
    ["scripts/docs/colour.cs", .. check ? new[] { "--", "--check" } : []],
    ["scripts/docs/readme.cs", .. check ? new[] { "--", "--check" } : []],
];
foreach (var step in steps)
{
    using var process = Process.Start(new ProcessStartInfo("dotnet", ["run", .. step]))!;
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        Console.Error.WriteLine($"scripts/docs.cs: {step[0]} failed.");
        return process.ExitCode;
    }
}

return 0;
