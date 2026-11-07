using System.Globalization;
using System.Text;

namespace TrendPredictionWeb.Services;

public record ChartPoint(DateTime Time, double Value);

public static class ReportCharts
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public const string Positive = "#3dba7e";
    public const string Neutral = "#cbd2de";
    public const string Negative = "#f6a5b1";

    public static string LineChartSvg(List<ChartPoint> points, string color, int width = 520, int height = 150,
        string? labelFmt = null, double? fixedMin = null, double? fixedMax = null, double? fillTo = null)
    {
        const int left = 44, right = 14, top = 16, bottom = 26;
        var w = width - left - right;
        var h = height - top - bottom;

        var ordered = points.OrderBy(p => p.Time).ToList();
        var minT = ordered.First().Time.Ticks;
        var maxT = ordered.Last().Time.Ticks;
        var minV = fixedMin ?? ordered.Min(p => p.Value);
        var maxV = fixedMax ?? ordered.Max(p => p.Value);

        if (Math.Abs(maxV - minV) < 1e-9) { minV -= 1; maxV += 1; }
        var spanT = Math.Max(1, maxT - minT);

        var axisFmt = (maxV - minV) >= 5 ? "0" : "0.#";
        var valueFmt = labelFmt ?? axisFmt;

        double Xn(DateTime t) => left + (t.Ticks - minT) / (double)spanT * w;
        double Yn(double v) => top + (1 - (v - minV) / (maxV - minV)) * h;
        string X(DateTime t) => Xn(t).ToString("0.##", Inv);
        string Y(double v) => Yn(v).ToString("0.##", Inv);

        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">");

        var mid = (minV + maxV) / 2;
        foreach (var v in new[] { maxV, mid, minV })
        {
            sb.Append($"<line x1=\"{left}\" y1=\"{Y(v)}\" x2=\"{width - right}\" y2=\"{Y(v)}\" stroke=\"#e5e7eb\" stroke-width=\"1\"/>");
            sb.Append($"<text x=\"{left - 5}\" y=\"{(Yn(v) + 3).ToString("0.##", Inv)}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"end\">{v.ToString(axisFmt, Inv)}</text>");
        }

        var baseY = top + h + 16;
        sb.Append($"<text x=\"{left}\" y=\"{baseY}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"start\">{ordered.First().Time.ToString("d MMM", Inv)}</text>");
        sb.Append($"<text x=\"{width - right}\" y=\"{baseY}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"end\">{ordered.Last().Time.ToString("d MMM", Inv)}</text>");

        var pts = string.Join(" ", ordered.Select(p => $"{X(p.Time)},{Y(p.Value)}"));
        var baseV = fillTo ?? minV;
        var area = $"{X(ordered.First().Time)},{Y(baseV)} {pts} {X(ordered.Last().Time)},{Y(baseV)}";
        sb.Append($"<polygon points=\"{area}\" fill=\"{color}\" fill-opacity=\"0.12\" stroke=\"none\"/>");
        sb.Append($"<polyline points=\"{pts}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"2\" stroke-linejoin=\"round\"/>");

        foreach (var p in ordered)
            sb.Append($"<circle cx=\"{X(p.Time)}\" cy=\"{Y(p.Value)}\" r=\"2.5\" fill=\"{color}\"/>");

        var last = ordered.Last();
        sb.Append($"<circle cx=\"{X(last.Time)}\" cy=\"{Y(last.Value)}\" r=\"4.5\" fill=\"{color}\"/>");
        sb.Append($"<text x=\"{X(last.Time)}\" y=\"{(Yn(last.Value) - 8).ToString("0.##", Inv)}\" font-size=\"10\" font-weight=\"bold\" fill=\"{color}\" text-anchor=\"end\">{last.Value.ToString(valueFmt, Inv)}</text>");

        sb.Append("</svg>");
        return sb.ToString();
    }

    public static string DonutSvg(int posPct, int neuPct, int negPct, string centerBig, string centerSmall, string centerColor, int size = 130)
    {
        var c = size / 2.0;
        var sw = size * 0.17;
        var r = c - sw / 2;

        string F(double v) => v.ToString("0.##", Inv);
        string P(double deg)
        {
            var rad = deg * Math.PI / 180.0;
            return F(c + r * Math.Cos(rad)) + " " + F(c + r * Math.Sin(rad));
        }

        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 {size} {size}\">");
        sb.Append($"<circle cx=\"{F(c)}\" cy=\"{F(c)}\" r=\"{F(r)}\" fill=\"none\" stroke=\"#eef0f5\" stroke-width=\"{F(sw)}\"/>");

        var start = -90.0;
        foreach (var (value, color) in new (int, string)[] { (posPct, Positive), (neuPct, Neutral), (negPct, Negative) })
        {
            if (value <= 0) continue;

            if (value >= 100)
            {
                sb.Append($"<circle cx=\"{F(c)}\" cy=\"{F(c)}\" r=\"{F(r)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{F(sw)}\"/>");
                break;
            }

            var sweep = value * 3.6;
            var end = start + sweep;
            var large = sweep > 180 ? 1 : 0;
            sb.Append($"<path d=\"M {P(start)} A {F(r)} {F(r)} 0 {large} 1 {P(end)}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"{F(sw)}\"/>");
            start = end;
        }

        sb.Append($"<text x=\"{F(c)}\" y=\"{F(c + size * 0.04)}\" font-size=\"{F(size * 0.2)}\" font-weight=\"bold\" fill=\"#111827\" text-anchor=\"middle\">{centerBig}</text>");
        sb.Append($"<text x=\"{F(c)}\" y=\"{F(c + size * 0.17)}\" font-size=\"{F(size * 0.09)}\" font-weight=\"bold\" fill=\"{centerColor}\" text-anchor=\"middle\">{centerSmall}</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }
}