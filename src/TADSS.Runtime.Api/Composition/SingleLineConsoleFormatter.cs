using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Serilog.Events;
using Serilog.Formatting;
using Serilog.Formatting.Display;

namespace TADSS.Runtime.Api.Composition;

/// <summary>
/// Định dạng của sink Console (khóa <c>formatter</c> trong cấu hình Serilog): mỗi log một dòng <c>[giờ mức] [CorrelationId] nội dung</c>;
/// nội dung nhiều dòng (câu SQL của EF Core) gộp về một dòng, không in khối thuộc tính (file log và OTLP vẫn giữ đủ). Exception in ở các dòng sau.
/// </summary>
public sealed class SingleLineConsoleFormatter : ITextFormatter
{
    /// <summary>Phần đầu mỗi dòng: giờ, mức (3 chữ), mã tương quan của request (trống với log nền).</summary>
    public const string PrefixTemplate = "[{Timestamp:HH:mm:ss} {Level:u3}] [{CorrelationId}] ";

    private static readonly Regex LineBreaks = new(@"\s*\r?\n\s*", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly MessageTemplateTextFormatter _prefix = new(PrefixTemplate, CultureInfo.InvariantCulture);
    private readonly MessageTemplateTextFormatter _message = new("{Message:lj}", CultureInfo.InvariantCulture);

    /// <summary>
    /// Console Windows mặc định dùng code page cũ nên chữ tiếng Việt thành dấu "?": đặt UTF-8 khi đầu ra là console thật
    /// (đầu ra bị chuyển hướng như container, file đã là UTF-8; console không gắn được thì bỏ qua).
    /// </summary>
    public SingleLineConsoleFormatter()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // Không có console để đổi code page: giữ nguyên, log vẫn ghi được
        }
    }

    /// <inheritdoc />
    public void Format(LogEvent logEvent, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(output);

        _prefix.Format(logEvent, output);
        using var message = new StringWriter(CultureInfo.InvariantCulture);
        _message.Format(logEvent, message);
        output.Write(LineBreaks.Replace(message.ToString().Trim(), " "));
        output.WriteLine();

        if (logEvent.Exception is not null)
        {
            output.WriteLine(logEvent.Exception);
        }
    }
}
