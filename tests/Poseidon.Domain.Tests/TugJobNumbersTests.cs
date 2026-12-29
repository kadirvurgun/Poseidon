using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// UAT-QA-016: short sequential tug job numbers per tenant and year. Synthetic values only.
public sealed class TugJobNumbersTests
{
    [Fact]
    public void First_number_of_a_year_starts_at_one_and_is_padded() =>
        Assert.Equal("RMK-2026-0001", TugJobNumbers.Next([], 2026));

    [Fact]
    public void Next_number_follows_the_highest_number_of_the_same_year_only()
    {
        string[] taken = ["RMK-2026-0001", "RMK-2026-0012", "RMK-2025-0400", "TUG-8feb0fd4abd5417faaaaf5ec8f917f7a", "TUG-SYN-1", "RMK-2026-12x4"];
        Assert.Equal("RMK-2026-0013", TugJobNumbers.Next(taken, 2026));
        Assert.Equal("RMK-2025-0401", TugJobNumbers.Next(taken, 2025));
    }

    [Fact]
    public void Numbers_beyond_four_digits_keep_counting()
    {
        Assert.Equal("RMK-2026-10000", TugJobNumbers.Next(["RMK-2026-9999"], 2026));
        Assert.Equal("RMK-2026-10001", TugJobNumbers.Next(["RMK-2026-9999", "RMK-2026-10000"], 2026));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("RMK-2026-")]
    [InlineData("RMK-2026-001")]
    [InlineData("RMK-2026-0000")]
    [InlineData("rmk-2026-0001")]
    public void Foreign_or_malformed_text_is_not_a_sequence(string? number) => Assert.Null(TugJobNumbers.Sequence(number, 2026));

    [Fact]
    public void Formatting_refuses_impossible_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TugJobNumbers.Format(2026, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TugJobNumbers.Format(0, 1));
        Assert.True(TugJobNumbers.Format(2026, 1).Length <= 40);
    }

    // Review item 6: a long vessel code no longer cuts two seed numbers into one; the rule matches the migration's SQL.
    [Fact]
    public void Synthetic_seed_numbers_fit_and_never_meet()
    {
        var vessel = Guid.Parse("3a1b2c4d-5e6f-4789-9abc-def012345678");
        Assert.Equal("RMK-SYN-FICT-TUG-1", TugJobNumbers.Synthetic("FICT-TUG-1", vessel));
        var exact31 = new string('C', 31); Assert.Equal("RMK-SYN-" + exact31, TugJobNumbers.Synthetic(exact31, vessel));
        var cut = TugJobNumbers.Synthetic(new string('C', 32), vessel);
        Assert.Equal("RMK-SYN-" + new string('C', 22) + "-3a1b2c4d5", cut); Assert.Equal(40, cut.Length);
        var shared = new string('D', 40);
        Assert.NotEqual(TugJobNumbers.Synthetic(shared + "1", vessel), TugJobNumbers.Synthetic(shared + "2", Guid.Parse("4a1b2c4d-5e6f-4789-9abc-def012345678")));
        Assert.All(new[] { new string('E', 1), new string('E', 31), new string('E', 64) }, code => Assert.True(TugJobNumbers.Synthetic(code, vessel).Length <= TugJobNumbers.MaxLength));
        Assert.Throws<ArgumentException>(() => TugJobNumbers.Synthetic("", vessel));
    }
}
