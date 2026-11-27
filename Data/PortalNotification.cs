namespace CampusIstu.Data;

public class PortalNotification
{
    public int Id { get; set; }
    public required string RecipientId { get; set; }
    public required string Text { get; set; }
    public required string Link { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsRead { get; set; }
}
