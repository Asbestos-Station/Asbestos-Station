using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// Asbestos-Station tables. Kept in this partial so upstream Model.cs only needs one hook line
public abstract partial class ServerDbContext
{
    public DbSet<AsbestosMercAccount> AsbestosMercAccount { get; set; } = default!;

    public DbSet<AsbestosSavedShip> AsbestosSavedShip { get; set; } = default!;

    private static void AsbestosOnModelCreating(ModelBuilder modelBuilder)
    {
        // one merc account per character. Deleting the character deletes the account;
        // editing the character keeps it (profile rows are updated in place)
        modelBuilder.Entity<AsbestosMercAccount>()
            .HasOne(a => a.Profile)
            .WithOne()
            .HasForeignKey<AsbestosMercAccount>(a => a.ProfileId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<AsbestosMercAccount>()
            .ToTable(t => t.HasCheckConstraint("CK_asbestos_merc_account_balance_non_negative", "balance >= 0"));

        modelBuilder.Entity<AsbestosSavedShip>()
            .HasOne(s => s.Profile)
            .WithMany()
            .HasForeignKey(s => s.ProfileId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// persistent mercenary currency balance of one character
/// </summary>
[Table("asbestos_merc_account")]
public sealed class AsbestosMercAccount
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int ProfileId { get; set; }

    public Profile Profile { get; set; } = default!;

    public int Balance { get; set; }
}

/// <summary>
/// A ship a character has stored in the hangar, or took out of it (<see cref="CheckedOut"/>)
/// </summary>
[Table("asbestos_saved_ship")]
public sealed class AsbestosSavedShip
{
    public int Id { get; set; }

    public int ProfileId { get; set; }

    public Profile Profile { get; set; } = default!;

    [MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    /// <summary>vessel prototype it was bought as</summary>
    [MaxLength(128)]
    public string Vessel { get; set; } = string.Empty;

    /// <summary>gzipped map YAML</summary>
    public byte[] Data { get; set; } = [];

    public int Value { get; set; }

    public int EntityCount { get; set; }

    /// <summary>in a round right now, or lost with the round it was taken into</summary>
    public bool CheckedOut { get; set; }

    /// <summary>round it was last stored or taken out in</summary>
    public int RoundId { get; set; }

    public System.DateTime SavedAt { get; set; }
}
