using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CampusIstu.Data;

public static class BookingRules
{
    public record Resource(int Id, string Name, string Type, string Description);

    public static IReadOnlyList<Resource> Resources { get; } =
    [
        new(1, "Аудитория 2–305", "Аудитория", "Компьютерный класс на 20 мест."),
        new(2, "Аудитория 1–208", "Аудитория", "Переговорная на 8 мест."),
        new(3, "Аудитория 4–102", "Аудитория", "Проектор и 24 места."),
        new(4, "Портативный проектор", "Оборудование", "Комплект с кабелем HDMI.")
    ];

    public const int Opens = 8 * 60;
    public const int Closes = 20 * 60;
    public const int Step = 30;
    public static DateTime CampusNow => DateTime.UtcNow.AddHours(4);
    public static DateOnly Today => DateOnly.FromDateTime(CampusNow);
    public static DateOnly LastDay => Today.AddDays(90);

    public static bool IsResource(int id) => Resources.Any(resource => resource.Id == id);
    public static string Time(int minute) => $"{minute / 60:00}:{minute % 60:00}";
    public static string ResourceName(int id) => Resources.First(resource => resource.Id == id).Name;
    public static string CalendarUrl(int id, DateOnly day) => $"/booking?resource={id}&week={day:yyyy-MM-dd}";
    public static string Interval(Booking booking) => $"{booking.Day:dd.MM.yyyy}, {Time(booking.StartMinute)}–{Time(booking.EndMinute)}";

    public static Booking? Create(int resource, string owner, DateOnly day, TimeOnly start, TimeOnly end,
        bool maintenance, string? reason)
    {
        var now = CampusNow;
        var today = DateOnly.FromDateTime(now);
        var from = start.Hour * 60 + start.Minute;
        var to = end.Hour * 60 + end.Minute;

        if (!IsResource(resource) || day < today || day > today.AddDays(90) ||
            day.ToDateTime(start) <= now || from < Opens || to > Closes || from >= to ||
            from % Step != 0 || to % Step != 0 || (!maintenance && to - from > 180) ||
            start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0)
            return null;

        var booking = new Booking
        {
            OwnerId = owner, ResourceId = resource, Day = day, StartMinute = from, EndMinute = to,
            Maintenance = maintenance, Reason = reason
        };
        for (var minute = from; minute < to; minute += Step)
            booking.Slots.Add(new BookingSlot { ResourceId = resource, Day = day, Minute = minute });
        return booking;
    }

    public static bool HasSlotConflict(DbUpdateException error) =>
        error.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 }
            or PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_BookingSlot" };
}
