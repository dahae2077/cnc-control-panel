/*
 * GCSpline.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Static helper for cubic/quadratic Bezier spline point generation.
/// </summary>
public static class GCSpline
{
    private const double MinStep = 0.002d;
    private const double MaxStep = 0.1d;
    private const double Sigma = 0.1d;

    public static List<Point3D> GeneratePoints(double[] start, Point2D first, Point2D second,
        double[] end, double arcResolution, bool isRelative = false)
    {
        double t = 0d, step = MaxStep;
        Point2D bez_target = new Point2D(start[0], start[1]);
        List<Point3D> segments = new List<Point3D>();

        while (t < 1d)
        {
            bool did_reduce = false;
            double new_t = t + step;

            if (new_t > 1d)
                new_t = 1d;

            double new_pos0 = EvalBezier(start[0], first.X, second.X, end[0], new_t),
                   new_pos1 = EvalBezier(start[1], first.Y, second.Y, end[1], new_t);

            while (new_t - t >= MinStep)
            {
                double candidate_t = 0.5f * (t + new_t),
                       candidate_pos0 = EvalBezier(start[0], first.X, second.X, end[0], candidate_t),
                       candidate_pos1 = EvalBezier(start[1], first.Y, second.Y, end[1], candidate_t),
                       interp_pos0 = 0.5f * (bez_target.X + new_pos0),
                       interp_pos1 = 0.5f * (bez_target.Y + new_pos1);

                if (Dist1(candidate_pos0, candidate_pos1, interp_pos0, interp_pos1) <= Sigma)
                    break;

                new_t = candidate_t;
                new_pos0 = candidate_pos0;
                new_pos1 = candidate_pos1;
                did_reduce = true;
            }

            if (!did_reduce)
            {
                while (new_t - t > MaxStep)
                {
                    double candidate_t = t + 2d * (new_t - t);
                    if (candidate_t >= 1.0f)
                        break;

                    double candidate_pos0 = EvalBezier(start[0], first.X, second.X, end[0], candidate_t),
                           candidate_pos1 = EvalBezier(start[1], first.Y, second.Y, end[1], candidate_t),
                           interp_pos0 = 0.5f * (bez_target.X + candidate_pos0),
                           interp_pos1 = 0.5f * (bez_target.Y + candidate_pos1);

                    if (Dist1(new_pos0, new_pos1, interp_pos0, interp_pos1) > Sigma)
                        break;

                    new_t = candidate_t;
                    new_pos0 = candidate_pos0;
                    new_pos1 = candidate_pos1;
                }
            }

            step = new_t - t;
            t = new_t;

            bez_target.X = new_pos0;
            bez_target.Y = new_pos1;

            segments.Add(new Point3D(bez_target.X, bez_target.Y, end[2]));
        }

        return segments;
    }

    private static double Interp(double a, double b, double t)
    {
        return (1d - t) * a + t * b;
    }

    private static double EvalBezier(double a, double b, double c, double d, double t)
    {
        double iab = Interp(a, b, t),
               ibc = Interp(b, c, t),
               icd = Interp(c, d, t),
               iabc = Interp(iab, ibc, t),
               ibcd = Interp(ibc, icd, t);
        return Interp(iabc, ibcd, t);
    }

    private static double Dist1(double x1, double y1, double x2, double y2)
    {
        return Math.Abs(x1 - x2) + Math.Abs(y1 - y2);
    }
}
