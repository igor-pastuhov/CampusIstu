using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CampusIstu.Pages;

public class SectionModel : PageModel
{
    public record Block(string Title, string Text);
    public record Lesson(string Group, string Day, string Time, string Subject, string Room);

    private static readonly Dictionary<string, Block[]> SectionContent = new()
    {
        ["/admissions"] =
        [
            new("Выберите направление", "Начните с факультетов. Уточните уровень образования, формат обучения и перечень вступительных испытаний для выбранного направления."),
            new("Подготовьте документы", "Заранее подготовьте документ, удостоверяющий личность, и документ об образовании. Состав заявления, сроки и правила зачисления уточните у приёмной комиссии."),
            new("Свяжитесь с приёмной комиссией", "Вопросы можно отправить на pk@istu.ru или задать по телефону +7 (3412) 77-62-62.")
        ],
        ["/schedule"] = [],
        ["/faculties"] =
        [
            new("Информационные технологии, радиоэлектроника и приборостроение", "Программирование, вычислительные системы, радиоэлектроника и приборостроение."),
            new("Машиностроение", "Проектирование машин и технологические процессы производства."),
            new("Строительство, архитектура и дизайн", "Проектирование зданий, архитектурная среда и дизайн."),
            new("Институт энергетики", "Электротехника, энергетические системы и их эксплуатация.")
        ],
        ["/career"] =
        [
            new("Практика", "Уточните сроки и правила оформления у руководителя практики на кафедре. Если нашли компанию самостоятельно, согласуйте место и задачи с университетом."),
            new("Стажировки", "Для первого отклика подготовьте резюме, короткое описание учебного проекта и ссылку на репозиторий. Укажите график, который можно совмещать с занятиями."),
            new("Партнёрство с Directum", "ИжГТУ и Directum заключили соглашение о сотрудничестве. О сроках отбора на практику можно спросить у кафедры и в Центре карьеры.")
        ],
        ["/student-resources"] =
        [
            new("Учебные материалы", "Запишите названия дисциплин и уточните у преподавателей, в каких системах размещаются задания и методические материалы."),
            new("График занятий", "В разделе расписания можно посмотреть, как устроен выбор группы и дня на примере демонстрационных данных."),
            new("Практика и трудоустройство", "Сроки практики согласуйте с кафедрой. В разделе карьеры есть памятка по подготовке к первому отклику.")
        ],
        ["/contacts"] =
        [
            new("Главный корпус", "426069, Ижевск, ул. Студенческая, 7. Единый телефон: +7 (3412) 77-60-55. Почта: info@istu.ru."),
            new("Приёмная комиссия", "Ижевск, ул. Студенческая, 7, корпус 1, кабинет 108. Телефон: +7 (3412) 77-62-62. Почта: pk@istu.ru.")
        ],
        ["/news/transition-office"] =
        [
            new("Студенческая инициатива", "27 ноября ИжГТУ сообщил об открытии студенческого офиса «Переход». Появление офиса стало событием в жизни университетского сообщества.")
        ],
        ["/news/career-centres"] =
        [
            new("Встреча университетов", "В ИжГТУ прошёл круглый стол о работе университетских центров карьеры. Темой встречи стали практики сопровождения студентов при выборе профессионального направления и поиске работы.")
        ],
        ["/news/directum-partnership"] =
        [
            new("Сотрудничество в образовании", "В июле 2026 года ИжГТУ и Directum закрепили многолетнее партнёрство соглашением. Стороны договорились расширить участие специалистов компании в преподавании. Студенты университета также проходят в Directum практику и стажировки.")
        ]
    };

    public static IReadOnlyList<string> Groups { get; } = ["Демо-ИТ-31", "Демо-ИТ-32"];
    public static IReadOnlyList<string> Days { get; } = ["Понедельник", "Среда", "Пятница"];

    private static readonly Lesson[] Schedule =
    [
        new(Groups[0], Days[0], "08:30–10:00", "Базы данных", "Демо-201"),
        new(Groups[0], Days[0], "10:15–11:45", "Веб-разработка", "Демо-305"),
        new(Groups[0], Days[1], "12:15–13:45", "Компьютерные сети", "Демо-208"),
        new(Groups[1], Days[0], "10:15–11:45", "Программирование", "Демо-303"),
        new(Groups[1], Days[2], "08:30–10:00", "Операционные системы", "Демо-210")
    ];

    public IndexModel.Entry Entry { get; private set; } = null!;
    public IReadOnlyList<Block> Blocks { get; private set; } = [];
    public IReadOnlyList<Lesson> Lessons { get; private set; } = [];
    public string Group { get; private set; } = "";
    public string? Day { get; private set; }

    public IActionResult OnGet(string slug, string? group, string? day)
    {
        var path = "/" + slug;
        var entry = IndexModel.Services.Concat(IndexModel.News).FirstOrDefault(item => item.Url == path);
        if (entry is null || !SectionContent.TryGetValue(path, out var blocks))
            return NotFound();

        Entry = entry;
        Blocks = blocks;
        if (path == "/schedule")
        {
            Group = Groups.FirstOrDefault(value => value == group) ?? Groups[0];
            Day = Days.FirstOrDefault(value => value == day);
            Lessons = Schedule.Where(lesson => lesson.Group == Group && (Day is null || lesson.Day == Day)).ToArray();
        }

        return Page();
    }
}
