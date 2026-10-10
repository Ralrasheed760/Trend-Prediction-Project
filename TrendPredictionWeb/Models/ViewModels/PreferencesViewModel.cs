using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels;

public class PreferencesViewModel
{
    public List<CategoryOption> Categories { get; set; } = new();
}

public class CategoryOption
{
    public int CategoryId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public bool Selected { get; set; }

    // الكلمات المختارة مفصولة بفاصلة (هذا اللي يرجع من الصفحة)
    public string? KeywordsText { get; set; }

    // كل كلمات الفئة من الداتابيس للقائمة المنسدلة (للعرض فقط)
    public List<string> Suggestions { get; set; } = new();
}