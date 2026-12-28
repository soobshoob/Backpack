using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Backpack.Visual.Brand;

/// <summary>
/// Текстовый фирменный знак «Space.tools» (Phase 4H): название шрифтом заголовков, точка внутри него — цветная. Точка — часть знака: стоит на базовой линии (InlineUIContainer, BaselineAlignment.Baseline), диаметр и
/// отступ — доли размера шрифта. Цвет — кисть логотипа темы (<c>Ko.LogoBrush</c>: в Emerald — изумрудный), свечение — эффект
/// акцента темы (<c>Ko.AccentGlowEffect</c>; в стилях без свечения он пуст). Доступное имя — «Space.tools».
/// Используется только там, где показан именно фирменный знак (логотип над меню, приветствие, «О программе»), а не в тексте,
/// именах файлов и идентификаторах.
/// </summary>
public static class Wordmark
{
    /// <summary>Диаметр точки и отступ от последней буквы в долях размера шрифта.</summary>
    public const double DotSize = 0.2, DotGap = 0.05;

    public static TextBlock Create(double fontSize, FontWeight weight)
    {
        var text = new TextBlock { FontSize = fontSize, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, Tag = "wordmark" };
        text.SetResourceReference(TextBlock.FontFamilyProperty, "Ko.HeadingFont");
        int at = AppInfo.ProductName.IndexOf('.');
        text.Inlines.Add(new Run(AppInfo.ProductName[..at]));
        double d = Math.Max(3, Math.Round(fontSize * DotSize, 1));
        var dot = new Ellipse { Width = d, Height = d, Margin = new Thickness(Math.Round(fontSize * DotGap, 1), 0, Math.Round(fontSize * DotGap, 1), 0), IsHitTestVisible = false, Tag = "brand-dot" };
        dot.SetResourceReference(Shape.FillProperty, "Ko.LogoBrush");
        dot.SetResourceReference(UIElement.EffectProperty, "Ko.AccentGlowEffect");
        text.Inlines.Add(new InlineUIContainer(dot) { BaselineAlignment = BaselineAlignment.Baseline });
        text.Inlines.Add(new Run(AppInfo.ProductName[(at + 1)..]));
        System.Windows.Automation.AutomationProperties.SetName(text, AppInfo.ProductName);
        return text;
    }

    /// <summary>Точка знака внутри созданного <see cref="Create"/> блока (для проверок).</summary>
    public static Ellipse? Dot(TextBlock wordmark) =>
        wordmark.Inlines.OfType<InlineUIContainer>().Select(c => c.Child).OfType<Ellipse>().FirstOrDefault();
}
