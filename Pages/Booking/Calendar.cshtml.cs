using CampusIstu.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using static CampusIstu.Data.BookingRules;
using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Pages.Booking;

[Authorize(Roles = "Student,Staff")]
public class CalendarModel(CampusDb db, UserManager<IdentityUser> users) : PageModel
{
    public record Period(int Start, int End, string Status);
    public record CalendarDay(DateOnly Day, IReadOnlyList<Period> Periods);

    public bool IsStaff => User.IsInRole(DemoAccounts.Staff);
    private string UserId => users.GetUserId(User)!;
    public Resource Selected { get; private set; } = Resources[0];
    public DateOnly Week { get; private set; }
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

        reason = reason?.Trim();
        if (maintenance && (string.IsNullOrEmpty(reason) || reason.Length > 160))
            return await InvalidAsync(400, "Укажите причину закрытия длиной до 160 символов.", resource, day);

        var booking = BookingRules.Create(resource, UserId, day, start, end, maintenance, maintenance ? reason : null);
        if (!ModelState.IsValid || booking is null)
            return await InvalidAsync(400, "Выберите будущее время с шагом 30 минут между 08:00 и 20:00. Бронь действует до трёх часов.", resource, day);

        db.Bookings.Add(booking);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (HasSlotConflict(ex))
        {
            db.ChangeTracker.Clear();
            return await InvalidAsync(409, "Этот интервал уже занят. Выберите другое время.", resource, day);
        }

        Notice = maintenance ? "Ресурс закрыт на выбранное время." : "Бронь подтверждена.";
        return RedirectToPage(new { resource, week = day.ToString("yyyy-MM-dd") });
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        var booking = await db.Bookings.Include(item => item.Slots).Include(item => item.Ticket)
            .SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == UserId);
        if (booking is null)
            return NotFound();
        if (!booking.Cancelled && IsUpcoming(booking))
        {
            booking.Cancelled = true;
            db.RemoveRange(booking.Slots);
            if (booking.Ticket is { } ticket)
            {
                var text = $"Обслуживание отменено: {ResourceName(booking.ResourceId)}, {Interval(booking)}.";
                ticket.History.Add(new TicketEvent { Actor = User.Identity!.Name!, CreatedAt = DateTime.UtcNow, Text = text });
                db.Notifications.Add(new PortalNotification { RecipientId = ticket.OwnerId, Text = text, Link = $"/requests/{ticket.Id}" });
            }
            else if (!booking.Maintenance)
            {
                db.Notifications.Add(new PortalNotification
                {
                    RecipientId = booking.OwnerId,
                    Text = $"Бронь отменена: {ResourceName(booking.ResourceId)}, {Interval(booking)}.",
                    Link = CalendarUrl(booking.ResourceId, booking.Day)
                });
            }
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
    public static bool IsUpcoming(CampusIstu.Data.Booking item) => item.Day.ToDateTime(new TimeOnly(item.StartMinute / 60, item.StartMinute % 60)) > CampusNow;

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
