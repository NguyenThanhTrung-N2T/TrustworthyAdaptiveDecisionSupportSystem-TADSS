using FluentAssertions;
using TADSS.Policy;
using TADSS.Policy.Facts;
using TADSS.Strategies.Default;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Equivalence;

/// <summary>
/// UT-16 (O1a, phần replay): trên các đơn SmashCourt thật trong <c>data/private/smashcourt_bookings.csv</c> (cùng ánh xạ với replay.py),
/// file chính sách đi kèm image cho cùng quyết định với <see cref="DefaultDecisionStrategy"/> cấu hình deploy. Bỏ qua khi máy không có dữ liệu.
/// </summary>
public class ReplayEquivalenceTests
{
    // Bản xuất hiện có: 215 dòng, cả 215 đều gửi được theo reject_reason của replay.py (có hóa đơn, có sân). Chốt cứng để bộ đọc
    // không lặng lẽ bỏ nhầm dòng; xuất lại dữ liệu thì cập nhật số này cùng lúc.
    private const int ExpectedBookingCount = 215;

    [PrivateDataFact(SmashCourtReplayCsv.FileName)]
    [Trait("CatalogId", "UT-16")]
    [Trait("Category", "PrivateData")]
    public async Task ShippedDefaultFile_MatchesCSharpDefault_OnEveryReplayedBooking()
    {
        var bookings = SmashCourtReplayCsv.Load();
        var shipped = DefaultPolicyEquivalenceTests.Parse(File.ReadAllText(RepositoryPaths.PolicyFile("smashcourt-default.json")));

        var (compared, mismatches) = await PolicyEquivalence.CompareAsync(
            new DefaultDecisionStrategy(DefaultPolicyGrid.OptionsFor("deploy")),
            new PolicyDecisionStrategy(shipped, new Dictionary<string, FieldType>()),
            bookings.Select(booking => (booking.BookingId, booking.Reservation)),
            DomainTestData.CreateContext());

        bookings.Should().HaveCount(ExpectedBookingCount);
        compared.Should().Be(ExpectedBookingCount);
        mismatches.Should().BeEmpty();
    }
}
