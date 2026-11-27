using CampusIstu.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Pages.Support;

[Authorize]
public class NotificationsModel(CampusDb db, UserManager<IdentityUser> users) : PageModel
{
    public List<PortalNotification> Items { get; private set; } = [];

    private IQueryable<PortalNotification> Mine =>
        db.Notifications.Where(item => item.RecipientId == users.GetUserId(User));

    public async Task OnGetAsync() =>
        Items = await Mine.AsNoTracking().OrderByDescending(item => item.Id).Take(50).ToListAsync();

    public async Task<IActionResult> OnPostReadAsync(int id)
    {
        var notification = await Mine.SingleOrDefaultAsync(item => item.Id == id);
        if (notification is null)
            return NotFound();

        notification.IsRead = true;
        await db.SaveChangesAsync();
        return LocalRedirect(notification.Link);
    }
}
