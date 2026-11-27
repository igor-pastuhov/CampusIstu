using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CampusIstu.Pages;

public class IndexModel : PageModel
{
    public record Entry(string Group, string Title, string Description, string Url, string? Date = null);

    public static IReadOnlyList<Entry> Services { get; } =
    [
        new("Абитуриентам", "Поступление", "Условия приёма и вступительные испытания.", "/admissions"),
        new("Студентам", "Расписание", "Демонстрационное расписание с выбором группы и дня.", "/schedule"),
        new("Образование", "Институты и факультеты", "Краткий обзор факультетов и институтов.", "/faculties"),
        new("Студентам", "Центр карьеры", "Практики, стажировки и помощь с трудоустройством.", "/career"),
        new("Студентам", "Учебные ресурсы", "Памятка об учебных материалах, расписании и практике.", "/student-resources"),
        new("Университет", "Контакты", "Контакты университета и приёмной комиссии.", "/contacts")
    ];

    public static IReadOnlyList<Entry> News { get; } =
    [
        new("Студенческая жизнь", "В ИжГТУ открылся офис «Переход»", "Новая площадка для студентов университета.", "/news/transition-office", "27 ноября 2026"),
        new("Карьера", "Как университеты развивают центры карьеры", "Круглый стол о практиках сопровождения студентов.", "/news/career-centres", "27 ноября 2026"),
        new("Партнёрство", "ИжГТУ и Directum подписали соглашение", "Вуз и разработчик расширяют сотрудничество в обучении студентов.", "/news/directum-partnership", "7 июля 2026")
    ];

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    public IReadOnlyList<Entry> Results { get; private set; } = [];

    public void OnGet()
    {
        Q = Q?.Trim();
        if (string.IsNullOrEmpty(Q))
            return;

        var terms = Q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Results = Services.Concat(News)
            .Where(entry => terms.All(term =>
                $"{entry.Group} {entry.Title} {entry.Description}".Contains(term, StringComparison.CurrentCultureIgnoreCase)))
            .ToArray();
    }
}
