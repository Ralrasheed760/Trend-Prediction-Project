using System.Globalization;
using System.Text;

namespace TrendPredictionWeb.Services;

// نقطة واحدة في الرسم: الوقت (UTC) والقيمة
public record ChartPoint(DateTime Time, double Value);

// يرسم خط بياني بسيط بصيغة SVG ليوضع داخل ملف الـ PDF
public static class ReportCharts
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string LineChartSvg(List<ChartPoint> points, string color, int width = 520, int height = 150)
    {
        const int left = 44, right = 14, top = 16, bottom = 26;
        var w = width - left - right;
        var h = height - top - bottom;

        var ordered = points.OrderBy(p => p.Time).ToList();
        var minT = ordered.First().Time.Ticks;
        var maxT = ordered.Last().Time.Ticks;
        var minV = ordered.Min(p => p.Value);
        var maxV = ordered.Max(p => p.Value);

        // لو كل القيم نفسها نوسّع المجال شوي عشان يطلع خط مستقيم
        if (Math.Abs(maxV - minV) < 1e-9) { minV -= 1; maxV += 1; }
        var spanT = Math.Max(1, maxT - minT);

        // الأرقام الكبيرة بدون كسور، والصغيرة بكسرين
        var axisFmt = (maxV - minV) >= 5 ? "0" : "0.##";

        double Xn(DateTime t) => left + (t.Ticks - minT) / (double)spanT * w;
        double Yn(double v) => top + (1 - (v - minV) / (maxV - minV)) * h;
        string X(DateTime t) => Xn(t).ToString("0.##", Inv);
        string Y(double v) => Yn(v).ToString("0.##", Inv);

        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"0 0 {width} {height}\">");

        // ثلاثة خطوط خفيفة مع أرقامها: الأعلى والوسط والأدنى
        var mid = (minV + maxV) / 2;
        foreach (var v in new[] { maxV, mid, minV })
        {
            sb.Append($"<line x1=\"{left}\" y1=\"{Y(v)}\" x2=\"{width - right}\" y2=\"{Y(v)}\" stroke=\"#e5e7eb\" stroke-width=\"1\"/>");
            sb.Append($"<text x=\"{left - 5}\" y=\"{(Yn(v) + 3).ToString("0.##", Inv)}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"end\">{v.ToString(axisFmt, Inv)}</text>");
        }

        // تاريخ البداية والنهاية تحت الخط
        var baseY = top + h + 16;
        sb.Append($"<text x=\"{left}\" y=\"{baseY}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"start\">{ordered.First().Time.ToString("d MMM", Inv)}</text>");
        sb.Append($"<text x=\"{width - right}\" y=\"{baseY}\" font-size=\"9\" fill=\"#6b7280\" text-anchor=\"end\">{ordered.Last().Time.ToString("d MMM", Inv)}</text>");

        // الخط
        var pts = string.Join(" ", ordered.Select(p => $"{X(p.Time)},{Y(p.Value)}"));
        sb.Append($"<polyline points=\"{pts}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"2\" stroke-linejoin=\"round\"/>");

        // نقاط صغيرة
        foreach (var p in ordered)
            sb.Append($"<circle cx=\"{X(p.Time)}\" cy=\"{Y(p.Value)}\" r=\"2.5\" fill=\"{color}\"/>");

        // آخر نقطة أكبر وعليها القيمة الحالية
        var last = ordered.Last();
        sb.Append($"<circle cx=\"{X(last.Time)}\" cy=\"{Y(last.Value)}\" r=\"4.5\" fill=\"{color}\"/>");
        sb.Append($"<text x=\"{X(last.Time)}\" y=\"{(Yn(last.Value) - 8).ToString("0.##", Inv)}\" font-size=\"10\" font-weight=\"bold\" fill=\"{color}\" text-anchor=\"end\">{last.Value.ToString("0.##", Inv)}</text>");

        sb.Append("</svg>");
        return sb.ToString();
    }
}