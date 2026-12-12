using System;
using Gurobi;

namespace ResearchValidation
{
    internal sealed class NativeOutcome
    {
        internal string Status;
        internal string Detail;
    }

    internal static class NativeProbe
    {
        internal static NativeOutcome Run()
        {
            bool environmentStarted = false;
            try
            {
                using (var env = new GRBEnv(true))
                {
                    env.Set(GRB.IntParam.OutputFlag, 0);
                    env.Start();
                    environmentStarted = true;
                    using (var model = new GRBModel(env))
                    {
                        model.Set(GRB.DoubleParam.TimeLimit, 5);
                        model.Set(GRB.IntParam.Threads, 1);
                        var x = model.AddVar(0, 1, 0, GRB.BINARY, "x");
                        var y = model.AddVar(0, 1, 0, GRB.BINARY, "y");
                        model.AddConstr(x + y >= 1, "cover");
                        model.SetObjective(x + 2 * y, GRB.MINIMIZE);
                        model.Optimize();
                        bool valid = model.Status == GRB.Status.OPTIMAL && model.SolCount > 0
                            && Math.Abs(model.ObjVal - 1) <= 1e-8
                            && Math.Abs(x.X - 1) <= 1e-8 && Math.Abs(y.X) <= 1e-8;
                        return Result(valid ? "PASS" : "FAIL", valid
                            ? "two_binary_variables x=1 y=0 objective=1 status=OPTIMAL"
                            : "unexpected_probe_status_or_objective");
                    }
                }
            }
            catch (DllNotFoundException) { return Result("UNAVAILABLE", "native_library_not_found"); }
            catch (BadImageFormatException) { return Result("UNAVAILABLE", "native_architecture_mismatch"); }
            catch (GRBException ex) { return Result(environmentStarted ? "FAIL" : "UNAVAILABLE", "gurobi_error_code=" + ex.ErrorCode); }
            catch (Exception ex) { return Result("FAIL", "exception_type=" + ex.GetType().Name); }
        }

        private static NativeOutcome Result(string status, string detail)
        {
            return new NativeOutcome { Status = status, Detail = detail };
        }
    }
}
