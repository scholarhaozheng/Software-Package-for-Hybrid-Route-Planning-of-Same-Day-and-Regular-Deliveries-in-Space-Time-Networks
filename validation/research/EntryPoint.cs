using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace ResearchValidation
{
    internal sealed class CheckResult
    {
        internal string Name;
        internal bool Passed;
        internal string Detail;
    }

    internal static class EntryPoint
    {
        private static int Main(string[] args)
        {
            if (args.Length != 2)
            {
                Console.Error.WriteLine("Usage: ResearchChecks <Gurobi110.NET.dll> <results.json>");
                return 64;
            }
            string assemblyPath = Path.GetFullPath(args[0]);
            AppDomain.CurrentDomain.AssemblyResolve += (sender, request) =>
                new AssemblyName(request.Name).Name == "Gurobi110.NET"
                    ? Assembly.LoadFrom(assemblyPath) : null;
            return RunChecks(args[1]);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunChecks(string resultPath)
        {
            List<CheckResult> checks = ManagedChecks.Run();
            NativeOutcome native = NativeProbe.Run();
            foreach (var check in checks)
                Console.WriteLine((check.Passed ? "MANAGED_PASS " : "MANAGED_FAIL ") + check.Name
                    + (check.Passed ? "" : " " + check.Detail));
            Console.WriteLine("NATIVE_" + native.Status + " " + native.Detail);
            string json = "{\n  \"managed\": {\"passed\": " + checks.Count(c => c.Passed)
                + ", \"failed\": " + checks.Count(c => !c.Passed) + "},\n  \"checks\": [\n"
                + string.Join(",\n", checks.Select(c => "    {\"name\": " + Quote(c.Name)
                    + ", \"passed\": " + (c.Passed ? "true" : "false")
                    + ", \"detail\": " + Quote(c.Detail) + "}"))
                + "\n  ],\n  \"native\": {\"status\": " + Quote(native.Status)
                + ", \"detail\": " + Quote(native.Detail) + "}\n}\n";
            File.WriteAllText(resultPath, json);
            return checks.Any(c => !c.Passed) || native.Status == "FAIL" ? 1 : 0;
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
        }
    }
}
