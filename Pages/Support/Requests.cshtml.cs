using System.ComponentModel.DataAnnotations;
using CampusIstu.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Pages.Support;

[Authorize(Roles = "Student,Staff")]
public class RequestsModel(CampusDb db, UserManager<IdentityUser> users) : PageModel
{
    public static readonly string[] Categories = ["Компьютеры", "Сеть", "Аудитория", "Другое"];
    public static readonly string[] Priorities = ["Обычный", "Высокий"];

    public bool IsStaff => User.IsInRole(DemoAccounts.Staff);
    private string UserId => users.GetUserId(User)!;

    public bool NewForm => Request.Path == "/requests/new";
    public Ticket? Item { get; private set; }
    public IReadOnlyList<CampusIstu.Data.Booking> MaintenanceWindows { get; private set; } = [];
    public string? MaintenanceError { get; private set; }
    public List<Ticket> Tickets { get; private set; } = [];
    public Dictionary<string, string> StaffMembers { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? Query { get; set; }

    [BindProperty(SupportsGet = true)]
    public TicketStatus? Status { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Priority { get; set; }

    [BindProperty]
    public RequestInput Input { get; set; } = new();

    public class RequestInput
    {
        [Required, StringLength(30)]
        public string Category { get; set; } = "";
        [Required, StringLength(40)]
        public string Room { get; set; } = "";
        public int? ResourceId { get; set; }
        [Required, StringLength(2000)]
        public string Description { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (NewForm)
            return IsStaff ? StatusCode(403) : Page();

        var visible = db.Tickets.AsNoTracking();
        if (!IsStaff)
            visible = visible.Where(ticket => ticket.OwnerId == UserId);

        if (id is int ticketId)
        {
            Item = await visible.Include(ticket => ticket.History.OrderBy(entry => entry.Id))
                .SingleOrDefaultAsync(ticket => ticket.Id == ticketId);
            if (Item is null)
                return NotFound();

            MaintenanceWindows = await db.Bookings.AsNoTracking()
                .Where(booking => booking.TicketId == ticketId).OrderByDescending(booking => booking.Id).ToListAsync();

            if (IsStaff && Item.Status == TicketStatus.New)
                StaffMembers = (await users.GetUsersInRoleAsync(DemoAccounts.Staff))
                    .OrderBy(user => user.UserName).ToDictionary(user => user.Id, user => user.UserName!);
            return Page();
        }

        if (!string.IsNullOrWhiteSpace(Query))
        {
            var query = Query.Trim();
            visible = visible.Where(ticket => ticket.Description.Contains(query) || ticket.Room.Contains(query)
                || ticket.Category.Contains(query));
        }
        if (Status is TicketStatus status)
            visible = visible.Where(ticket => ticket.Status == status);
        if (Priorities.Contains(Priority))
            visible = visible.Where(ticket => ticket.Priority == Priority);

        Tickets = await visible.OrderByDescending(ticket => ticket.Id).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        if (IsStaff)
            return StatusCode(403);

        if (!Categories.Contains(Input.Category))
            ModelState.AddModelError("Input.Category", "Выберите категорию из списка.");

        if (Input.ResourceId is int resource && !BookingRules.IsResource(resource))
            ModelState.AddModelError("Input.ResourceId", "Выберите ресурс из каталога.");

        if (!ModelState.IsValid)
            return Page();

        var ticket = new Ticket
        {
            OwnerId = UserId,
            Category = Input.Category,
            Room = Input.Room.Trim(),
            ResourceId = Input.ResourceId,
            Description = Input.Description.Trim(),
            Priority = Priorities[0]
        };
        AddEvent(ticket, "Заявка создана");
        db.Tickets.Add(ticket);
        await db.SaveChangesAsync();
        return LocalRedirect($"/requests/{ticket.Id}");
    }

    public async Task<IActionResult> OnPostUpdateAsync(int id, int version, string operation, string? assignee, string? priority, string? comment)
    {
        if (!IsStaff)
            return StatusCode(403);

        var ticket = await db.Tickets.FindAsync(id);
        if (ticket is null)
            return NotFound();
        if (ticket.Version != version)
            return ConflictResponse();

        switch (operation)
        {
            case "assign" when ticket.Status == TicketStatus.New:
                var user = await users.FindByIdAsync(string.IsNullOrEmpty(assignee) ? UserId : assignee);
                if (user is null || !await users.IsInRoleAsync(user, DemoAccounts.Staff))
                    return BadRequest("Выберите сотрудника.");
                if (!Priorities.Contains(priority))
                    return BadRequest("Выберите приоритет.");
                ticket.AssigneeId = user.Id;
                ticket.AssigneeName = user.UserName;
                ticket.Priority = priority!;
                ticket.Status = TicketStatus.Active;
                AddEvent(ticket, $"В работе у {user.UserName}. Приоритет: {priority}.");
                break;

            case "close" when ticket.Status == TicketStatus.Active && ticket.AssigneeId == UserId:
                if (string.IsNullOrWhiteSpace(comment) || comment.Trim().Length > 1000)
                    return BadRequest("Для закрытия нужен комментарий длиной до 1000 символов.");
                ticket.Status = TicketStatus.Closed;
                AddEvent(ticket, "Закрыта. " + comment.Trim());
                break;

            default:
                return ConflictResponse();
        }

        Notify(ticket, $"Заявка №{ticket.Id} · {Label(ticket.Status)}");
        ticket.Version++;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ConflictResponse();
        }
        return LocalRedirect($"/requests/{id}");
    }

    public async Task<IActionResult> OnPostMaintenanceAsync(int id, int version, DateOnly day, TimeOnly start, TimeOnly end)
    {
        if (!IsStaff)
            return StatusCode(403);

        var ticket = await db.Tickets.FindAsync(id);
        if (ticket is null)
            return NotFound();
        if (ticket.Version != version || ticket.Status == TicketStatus.Closed)
            return await ShowMaintenanceErrorAsync(id, 409, "Заявка изменилась. Проверьте её текущий статус.");
        if (ticket.ResourceId is not int resource)
            return await ShowMaintenanceErrorAsync(id, 400, "К заявке не привязан ресурс.");

        var booking = BookingRules.Create(resource, UserId, day, start, end, true, $"Заявка №{id}");
        if (booking is null || ModelState.GetFieldValidationState("version") == Microsoft.AspNetCore.Mvc.ModelBinding.ModelValidationState.Invalid)
            return await ShowMaintenanceErrorAsync(id, 400, "Выберите будущее время между 08:00 и 20:00 с шагом 30 минут.");

        booking.TicketId = id;
        var text = $"Обслуживание назначено: {BookingRules.ResourceName(resource)}, {BookingRules.Interval(booking)}.";
        AddEvent(ticket, text);
        Notify(ticket, text);
        ticket.Version++;
        db.Bookings.Add(booking);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return await ShowMaintenanceErrorAsync(id, 409, "Заявка изменилась. Попробуйте ещё раз.");
        }
        catch (DbUpdateException error) when (BookingRules.HasSlotConflict(error))
        {
            return await ShowMaintenanceErrorAsync(id, 409, "Этот интервал уже занят. Выберите другое время.");
        }

        return LocalRedirect($"/requests/{id}");
    }

    private async Task<IActionResult> ShowMaintenanceErrorAsync(int id, int status, string message)
    {
        db.ChangeTracker.Clear();
        Response.StatusCode = status;
        MaintenanceError = message;
        return await OnGetAsync(id);
    }

    private void Notify(Ticket ticket, string text) => db.Notifications.Add(new PortalNotification
    {
        RecipientId = ticket.OwnerId,
        Text = text,
        Link = $"/requests/{ticket.Id}"
    });

    public bool CanClose(Ticket ticket) => IsStaff && ticket.AssigneeId == UserId && ticket.Status == TicketStatus.Active;

    private void AddEvent(Ticket ticket, string text) => ticket.History.Add(new TicketEvent
    {
        Actor = User.Identity!.Name!,
        CreatedAt = DateTime.UtcNow,
        Text = text
    });

    private ObjectResult ConflictResponse() => StatusCode(409, "Заявка изменилась. Вернитесь к списку и откройте её снова.");

    public static string Label(TicketStatus status) => status switch
    {
        TicketStatus.Active => "В работе",
        TicketStatus.Closed => "Закрыта",
        _ => "Новая"
    };
}
