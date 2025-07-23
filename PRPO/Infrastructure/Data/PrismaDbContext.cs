using Microsoft.EntityFrameworkCore;

public class PrismaDbContext : DbContext
{
    public PrismaDbContext(DbContextOptions<PrismaDbContext> options)
        : base(options) { }

    public DbSet<UmRole> UmRoles { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UmRole>().HasNoKey(); // jika tanpa primary key
        base.OnModelCreating(modelBuilder);
    }
}