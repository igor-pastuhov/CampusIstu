using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Data;

public sealed class PostgresCampusDb(DbContextOptions<PostgresCampusDb> options) : CampusDb(options);
