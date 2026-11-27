using CampusIstu.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Pages.Booking;

[Authorize(Roles = "Student,Staff")]
public class CalendarModel(CampusDb db, UserManager<IdentityUser> users) : PageModel
{
    public record Resource(int Id, string Name, string Type, string Description);
    public record Period(int Start, int End, string Status);
    public record CalendarDay(DateOnly Day, IReadOnlyList<Period> Periods);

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
    private const int MaxDuration = 180;
    public static DateTime CampusNow => DateTime.UtcNow.AddHours(4);
    public bool IsStaff => User.IsInRole(DemoAccounts.Staff);
    private string UserId => users.GetUserId(User)!;
    public Resource Selected { get; private set; } = Resources[0];
    public DateOnly Week { get; private set; }
    public DateOnly Today => DateOnly.FromDateTime(CampusNow);
    public DateOnly LastDay => Today.AddDays(90);
    public IReadOnlyList<CalendarDay> Calendar { get; private set; } = [];
    public IReadOnlyList<CampusIstu.Data.Booking> History { get; private set; } = [];

    [TempData]
    public string? Notice { get; set; }

    public async Task<IActionResult> OnGetAsync(int? resource, DateOnly? week)
    {
        await LoadAsync(resource ?? Resources[0].Id, week ?? Today);
        return Page();
    }

    public async Task<IActionResult> OnPostReserveAsync(int resource, DateOnly day, TimeOnly start, TimeOnly end,
        bool maintenance, string? reason)
    {
        if (maintenance && !IsStaff)
            return StatusCode(403);

        var from = start.Hour * 60 + start.Minute;
        var to = end.Hour * 60 + end.Minute;
        if (!ModelState.IsValid || !Resources.Any(item => item.Id == resource) ||
            day < Today || day > LastDay || day.ToDateTime(start) <= CampusNow ||
            from < Opens || to > Closes || from >= to || from % Step != 0 || to % Step != 0 ||
            start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0 ||
            (!maintenance && to - from > MaxDuration))
            return await InvalidAsync(400, "Выберите будущее время с шагом 30 минут между 08:00 и 20:00. Бронь действует до трёх часов.", resource, day);

        reason = reason?.Trim();
        if (maintenance && (string.IsNullOrEmpty(reason) || reason.Length > 160))
            return await InvalidAsync(400, "Укажите причину закрытия длиной до 160 символов.", resource, day);

        var booking = new CampusIstu.Data.Booking
        {
            OwnerId = UserId, ResourceId = resource, Day = day, StartMinute = from, EndMinute = to,
            Maintenance = maintenance, Reason = maintenance ? reason : null
        };
        for (var minute = from; minute < to; minute += Step)
            booking.Slots.Add(new BookingSlot { ResourceId = resource, Day = day, Minute = minute });

        db.Bookings.Add(booking);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: 1555 or 2067 })
        {
            db.ChangeTracker.Clear();
            return await InvalidAsync(409, "Этот интервал уже занят. Выберите другое время.", resource, day);
        }

        Notice = maintenance ? "Ресурс закрыт на выбранное время." : "Бронь подтверждена.";
        return RedirectToPage(new { resource, week = day.ToString("yyyy-MM-dd") });
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        var booking = await db.Bookings.Include(item => item.Slots)
            .SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == UserId);
        if (booking is null)
            return NotFound();
        if (!booking.Cancelled && IsUpcoming(booking))
        {
            booking.Cancelled = true;
            db.RemoveRange(booking.Slots);
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                return await InvalidAsync(409, "Запись уже изменилась. Обновите календарь.", booking.ResourceId, booking.Day);
            }
            Notice = "Запись отменена. Время снова доступно.";
        }
        return RedirectToPage(new { resource = booking.ResourceId, week = booking.Day.ToString("yyyy-MM-dd") });
    }

    public string? Error { get; private set; }
    public static string Time(int minute) => $"{minute / 60:00}:{minute % 60:00}";
    public static bool IsUpcoming(CampusIstu.Data.Booking item) => item.Day.ToDateTime(new TimeOnly(item.StartMinute / 60, item.StartMinute % 60)) > CampusNow;
    public static string ResourceName(int id) => Resources.First(item => item.Id == id).Name;

    private async Task<IActionResult> InvalidAsync(int status, string message, int resource, DateOnly day)
    {
        Response.StatusCode = status;
        Error = message;
        await LoadAsync(resource, day);
        return Page();
    }

    private async Task LoadAsync(int resource, DateOnly date)
    {
        Selected = Resources.FirstOrDefault(item => item.Id == resource) ?? Resources[0];
        if (date < Today || date > LastDay)
            date = Today;
        Week = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        var until = Week.AddDays(7);
        var active = await db.Bookings.AsNoTracking()
            .Where(item => item.ResourceId == Selected.Id && item.Day >= Week && item.Day < until && !item.Cancelled)
            .OrderBy(item => item.StartMinute).ToListAsync();

        Calendar = Enumerable.Range(0, 7).Select(offset =>
        {
            var day = Week.AddDays(offset);
            var periods = new List<Period>();
            var cursor = Opens;
            foreach (var item in active.Where(booking => booking.Day == day))
            {
                if (item.StartMinute > cursor)
                    periods.Add(new Period(cursor, item.StartMinute, "Свободно"));
                periods.Add(new Period(item.StartMinute, item.EndMinute, item.Maintenance ? "Закрыто" : "Занято"));
                cursor = item.EndMinute;
            }
            if (cursor < Closes)
                periods.Add(new Period(cursor, Closes, "Свободно"));
            return new CalendarDay(day, periods);
        }).ToArray();

        History = await db.Bookings.AsNoTracking().Where(item => item.OwnerId == UserId)
            .OrderByDescending(item => item.Id).Take(30).ToListAsync();
    }
}
