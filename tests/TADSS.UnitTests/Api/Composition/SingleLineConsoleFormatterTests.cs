using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Events;
using Serilog.Parsing;
using TADSS.Runtime.Api.Composition;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Api.Composition;

/// <summary>
/// UT-08: log console dễ đọc. Mỗi log một dòng <c>[giờ mức] [CorrelationId] nội dung</c>; câu SQL nhiều dòng của EF Core gộp về một dòng;
/// không in khối thuộc tính (file log, OTLP vẫn giữ); exception in sau dòng; <c>appsettings.json</c> trỏ đúng kiểu formatter.
/// </summary>
public class SingleLineConsoleFormatterTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 29, 22, 4, 49, TimeSpan.FromHours(7));

    private static string Render(string template, Exception? exception = null, params (string Name, object Value)[] properties)
    {
        var logEvent = new LogEvent(
            At,
            LogEventLevel.Information,
            exception,
            new MessageTemplateParser().Parse(template),
            properties.Select(p => new LogEventProperty(p.Name, new ScalarValue(p.Value))));
        using var output = new StringWriter();
        new SingleLineConsoleFormatter().Format(logEvent, output);
        return output.ToString();
    }

    /// <summary>Câu SQL nhiều dòng, thụt lề kiểu EF Core thành đúng một dòng, các đoạn cách nhau một dấu cách.</summary>
    [Fact]
    [Trait("CatalogId", "UT-08")]
    public void Format_MultiLineSqlMessage_WritesOneLine()
    {
        var output = Render(
            "Executed DbCommand ({Elapsed}ms)\n      SELECT d.decision_id\n      FROM tadss.decision_executions AS d\r\n      WHERE d.idempotency_key = @key",
            null, ("Elapsed", "46"), ("CorrelationId", "0HNQE573Q1UQN:00000007"));

        output.Should().Be(
            "[22:04:49 INF] [0HNQE573Q1UQN:00000007] Executed DbCommand (46ms) SELECT d.decision_id FROM tadss.decision_executions AS d WHERE d.idempotency_key = @key"
            + Environment.NewLine);
    }

    /// <summary>Chuỗi trong nội dung không có ngoặc kép (như <c>{Message:lj}</c>) và không còn khối JSON thuộc tính ở cuối dòng.</summary>
    [Fact]
    [Trait("CatalogId", "UT-08")]
    public void Format_PropertiesNotInMessage_AreNotPrinted()
    {
        var output = Render(
            "Quyết định {DecisionId}: {Status}",
            null,
            ("DecisionId", "1e510617"),
            ("Status", "NEED_APPROVAL"),
            ("CorrelationId", "c-1"),
            ("SourceContext", "TADSS.Application.Decisions.DecisionService"),
            ("RequestId", "0HNQE573Q1UQN:00000007"));

        output.Should().Be("[22:04:49 INF] [c-1] Quyết định 1e510617: NEED_APPROVAL" + Environment.NewLine);
    }

    /// <summary>Log nền (không trong request) không có CorrelationId: ngoặc vuông để trống như template cũ.</summary>
    [Fact]
    [Trait("CatalogId", "UT-08")]
    public void Format_WithoutCorrelationId_LeavesBracketsEmpty()
    {
        Render("Now listening on: {Address}", null, ("Address", "http://localhost:5296"))
            .Should().Be("[22:04:49 INF] [] Now listening on: http://localhost:5296" + Environment.NewLine);
    }

    /// <summary>Exception giữ nguyên nhiều dòng (stack trace cần đọc được), in ngay sau dòng log.</summary>
    [Fact]
    [Trait("CatalogId", "UT-08")]
    public void Format_WithException_WritesExceptionAfterTheLine()
    {
        var exception = new InvalidOperationException("hỏng");

        var output = Render("Lỗi khi ghi audit", exception, ("CorrelationId", "c-2"));

        var lines = output.Split(Environment.NewLine);
        lines[0].Should().Be("[22:04:49 INF] [c-2] Lỗi khi ghi audit");
        output.Should().Contain(exception.ToString());
    }

    /// <summary><c>appsettings.json</c> trỏ sink Console vào đúng kiểu formatter (sai tên kiểu thì Serilog không dựng được sink) và dựng được logger.</summary>
    [Fact]
    [Trait("CatalogId", "UT-08")]
    public void AppSettings_ConsoleSink_UsesSingleLineFormatter()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json"), optional: false)
            .Build();

        var console = configuration.GetSection("Serilog:WriteTo").GetChildren().Single(sink => sink["Name"] == "Console");
        console["Args:outputTemplate"].Should().BeNull("template sẽ tranh chỗ với formatter khi Serilog chọn overload");
        Type.GetType(console["Args:formatter"]!, throwOnError: true).Should().Be<SingleLineConsoleFormatter>();

        var build = () => new LoggerConfiguration().ReadFrom.Configuration(configuration).CreateLogger().Dispose();
        build.Should().NotThrow();
    }
}
