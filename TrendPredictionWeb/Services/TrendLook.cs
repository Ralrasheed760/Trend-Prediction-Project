using System.Globalization;
using Microsoft.AspNetCore.Html;

namespace TrendPredictionWeb.Services;

public static class TrendLook
{
    private const double FlatPercent = 1.0;

    public static int? Points(double? v)
    {
        if (v is not double d) return null;
        var frac = d > 1.0 ? d / 100.0 : d;
        return (int)Math.Round(frac * 100.0, MidpointRounding.AwayFromZero);
    }

    public static string StrengthWord(double? v)
    {
        var p = Points(v);
        if (p == null) return "-";
        return p < 35 ? "Low" : p < 45 ? "Moderate" : "High";
    }

    public static string ConfidenceWord(double? v)
    {
        var p = Points(v);
        if (p == null) return "-";
        return p < 50 ? "Low" : p < 65 ? "Moderate" : "High";
    }

    public static string PillStyle(string word) => word switch
    {
        "Low" => "background:#fef3c7;color:#92400e;",
        "Moderate" => "background:#dbeafe;color:#1d4ed8;",
        "High" => "background:#dcfce7;color:#15803d;",
        _ => "background:#f1f5f9;color:#64748b;"
    };

    public static string ChangeKind(double? g)
    {
        if (g is not double d) return "flat";
        return d > FlatPercent ? "up" : d < -FlatPercent ? "down" : "flat";
    }

    public static string ChangeWord(double? g) => ChangeKind(g) switch
    {
        "up" => "Increase",
        "down" => "Decrease",
        _ => "Stable"
    };

    public static string ChangeColor(double? g) => ChangeKind(g) switch
    {
        "up" => "#16a34a",
        "down" => "#dc2626",
        _ => "#64748b"
    };

    public static string ChangeText(double? g)
        => g is double d ? d.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%" : "-";

    public static string PredKind(string? p) => p?.Trim().ToLowerInvariant() switch
    {
        "increasing" => "up",
        "decreasing" => "down",
        _ => "flat"
    };

    public static string PredColor(string? p) => PredKind(p) switch
    {
        "up" => "#16a34a",
        "down" => "#dc2626",
        _ => "#64748b"
    };

    public static string PredLabel(string? p) => PredKind(p) switch
    {
        "up" => "Increasing",
        "down" => "Decreasing",
        _ => "Stable"
    };

    public static HtmlString Svg(string kind, int size = 16)
    {
        var s = size.ToString(CultureInfo.InvariantCulture);
        var open = $"<svg width=\"{s}\" height=\"{s}\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2.4\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\" style=\"flex:none;\">";
        var body = kind switch
        {
            "up" => "<polyline points=\"3 17 9 11 13 15 21 7\"/><polyline points=\"15 7 21 7 21 13\"/>",
            "down" => "<polyline points=\"3 7 9 13 13 9 21 17\"/><polyline points=\"15 17 21 17 21 11\"/>",
            "flat" => "<line x1=\"4\" y1=\"12\" x2=\"20\" y2=\"12\"/><polyline points=\"14 6 20 12 14 18\"/>",
            "arrow-up" => "<line x1=\"12\" y1=\"19\" x2=\"12\" y2=\"5\"/><polyline points=\"6 11 12 5 18 11\"/>",
            "arrow-down" => "<line x1=\"12\" y1=\"5\" x2=\"12\" y2=\"19\"/><polyline points=\"6 13 12 19 18 13\"/>",
            "bars" => "<line x1=\"6\" y1=\"20\" x2=\"6\" y2=\"13\"/><line x1=\"12\" y1=\"20\" x2=\"12\" y2=\"6\"/><line x1=\"18\" y1=\"20\" x2=\"18\" y2=\"10\"/>",
            "shield" => "<path d=\"M12 3l7 3v5c0 5-3 8-7 10-4-2-7-5-7-10V6z\"/><polyline points=\"9 12 11 14 15 10\"/>",
            "clock" => "<circle cx=\"12\" cy=\"12\" r=\"9\"/><path d=\"M12 7v5l3 2\"/>",
            _ => ""
        };
        return new HtmlString(open + body + "</svg>");
    }
}