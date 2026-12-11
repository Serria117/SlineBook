using System.Globalization;
using System.IO.Compression;
using System.Text;
using SlineBook.Application.Portal;
using SlineBook.Infrastructure.Portal.Captcha;
using SlineBook.Infrastructure.Portal.Gdt;

namespace SlineBook.DevTool;

/// <summary>
/// Pulls one period of e-invoices straight from hoadondientu.gdt.gov.vn without touching a dataset: it signs in,
/// lists both directions, downloads the detail JSON of every invoice and the original XML the portal has, and writes
/// them under <c>--out</c>. This exists to check the portal side before the screen is built (ADR-062).
/// </summary>
internal static class PortalFetchCommand
{
    private const string Usage =
        "portal-fetch --mst <MST> --from dd/MM/yyyy --to dd/MM/yyyy --out <dir> [--username <user>] [--password <pw>]\n"
        + "             [--purchase] [--sale] [--page-size 50]\n"
        + "  The password may come from SLINEBOOK_PORTAL_PASSWORD instead of the command line.\n"
        + "  Without --purchase/--sale both directions are fetched.";

    public static async Task<int> RunAsync(string[] args)
    {
        if (!Options.TryParse(args, out var options, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine(Usage);
            return 1;
        }

        Directory.CreateDirectory(options.JsonDirectory);
        Directory.CreateDirectory(options.XmlDirectory);

        Console.WriteLine($"MST {options.TaxCode} · {options.From:dd/MM/yyyy} – {options.To:dd/MM/yyyy}");
        Console.WriteLine($"Ghi vào {options.OutputDirectory}");

        using var client = new GdtPortalClient(
            new GdtSvgCaptchaSolver(),
            pacer: new PortalRequestPacer(),
            prompter: new FileCaptchaPrompter(options.OutputDirectory));

        Console.WriteLine("Đang đăng nhập...");
        var signIn = await client.AuthenticateAsync(options.Username, options.Password, CancellationToken.None);
        if (!signIn.Success)
        {
            Console.Error.WriteLine($"Đăng nhập thất bại: {signIn.Failure} {signIn.Message}");
            return 2;
        }

        var token = signIn.Token;
        var totals = new Totals();
        foreach (var direction in options.Directions)
        {
            foreach (var scope in PortalQueryScope.For(direction))
            {
                await FetchScopeAsync(client, options, token, direction, scope, totals);
            }
        }

        Console.WriteLine();
        Console.WriteLine($"Tổng: {totals.Invoices} hóa đơn · {totals.Json} chi tiết · {totals.XmlFiles} tệp XML"
            + $" · {totals.WithoutXml} không có XML gốc · {totals.Failed} lỗi");
        return totals.Failed == 0 ? 0 : 3;
    }

    private static async Task FetchScopeAsync(
        GdtPortalClient client,
        Options options,
        string token,
        PortalInvoiceDirection direction,
        PortalListScope scope,
        Totals totals)
    {
        var label = $"{Direction(direction)} · {Subsystem(scope.Subsystem)}"
            + (scope.ResultFilter is int filter ? $" · ttxly {filter}" : string.Empty);
        Console.WriteLine();
        Console.WriteLine($"== {label}");

        var inScope = new Dictionary<(string Series, string No), PortalInvoiceHeader>();
        var chunks = new Queue<(DateOnly From, DateOnly To)>();
        chunks.Enqueue((options.From, options.To));

        while (chunks.Count > 0)
        {
            var (from, to) = chunks.Dequeue();
            string? state = null;

            while (true)
            {
                var outcome = await client.QueryAsync(
                    new PortalInvoiceQuery(direction, scope.Subsystem, from, to, scope.ResultFilter, state, options.PageSize),
                    token,
                    CancellationToken.None);

                if (!outcome.Success)
                {
                    if (outcome.Failure == PortalQueryFailure.DayLimit && outcome.LimitDays is int limit && from != to)
                    {
                        Console.WriteLine($"   cổng chỉ cho {limit} ngày mỗi lượt; chia nhỏ {from:dd/MM}–{to:dd/MM}");
                        foreach (var part in Split(from, to, limit))
                        {
                            chunks.Enqueue(part);
                        }
                    }
                    else
                    {
                        Console.Error.WriteLine($"   lỗi: {outcome.Failure} {outcome.Message}");
                        totals.Failed++;
                    }

                    break;
                }

                foreach (var invoice in outcome.Page!.Invoices)
                {
                    inScope.TryAdd((invoice.Series, invoice.InvoiceNo), invoice);
                }

                Console.WriteLine($"   {from:dd/MM/yyyy}–{to:dd/MM/yyyy}: {outcome.Page.Invoices.Count} hóa đơn"
                    + $", tổng {outcome.Page.Total}, con trỏ {(outcome.Page.NextState ?? "hết")}");

                state = outcome.Page.NextState;
                if (state is null)
                {
                    break;
                }
            }
        }

        totals.Invoices += inScope.Count;

        var index = 0;
        foreach (var invoice in inScope.Values)
        {
            index++;
            var invoiceLabel = $"{invoice.Series}/{invoice.InvoiceNo}";

            var detail = await client.GetDetailAsync(invoice, token, CancellationToken.None);
            if (!detail.Success)
            {
                Console.WriteLine($"   [{index}] chi tiết {invoiceLabel}: {detail.Failure} · HTTP {detail.HttpStatus?.ToString(CultureInfo.InvariantCulture) ?? "-"} · {detail.Detail ?? detail.Message}");
                totals.Failed++;
            }
            else
            {
                var name = $"{SafeName(invoice.Series)}_{SafeName(invoice.InvoiceNo)}.json";
                await File.WriteAllBytesAsync(Path.Combine(options.JsonDirectory, name), detail.Json!);
                totals.Json++;
            }

            var xml = await client.GetOriginalXmlAsync(invoice, token, CancellationToken.None);
            if (xml.Success)
            {
                totals.XmlFiles += SaveXml(options.XmlDirectory, xml.Content!, xml.IsZip, invoiceLabel);
                continue;
            }

            if (xml.Failure == PortalXmlFailure.NotAvailable)
            {
                totals.WithoutXml++;
                continue;
            }

            Console.WriteLine($"   [{index}] XML {invoiceLabel}: {xml.Failure} · HTTP {xml.HttpStatus?.ToString(CultureInfo.InvariantCulture) ?? "-"} · {xml.Message}");
            totals.Failed++;
        }
    }


    private static IEnumerable<(DateOnly From, DateOnly To)> Split(DateOnly from, DateOnly to, int limitDays)
    {
        var start = from;
        while (start <= to)
        {
            var end = start.AddDays(limitDays - 1);
            if (end > to)
            {
                end = to;
            }

            yield return (start, end);
            start = end.AddDays(1);
        }
    }

    private static int SaveXml(string directory, byte[] content, bool isZip, string label)
    {
        if (!isZip)
        {
            var name = $"{SafeName(label.Replace('/', '_'))}.xml";
            File.WriteAllBytes(Path.Combine(directory, name), content);
            return 1;
        }

        using var stream = new MemoryStream(content);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var count = 0;
        foreach (var entry in archive.Entries.Where(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            count++;
            var name = $"{SafeName(label.Replace('/', '_'))}_{count:00}_{SafeName(entry.Name)}";
            using var target = File.Create(Path.Combine(directory, name));
            using var source = entry.Open();
            source.CopyTo(target);
        }

        return count;
    }

    private static string SafeName(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(Path.GetInvalidFileNameChars().Contains(character) ? '_' : character);
        }

        return builder.ToString();
    }

    private static string Direction(PortalInvoiceDirection direction) =>
        direction == PortalInvoiceDirection.Purchase ? "Mua vào" : "Bán ra";

    private static string Subsystem(PortalInvoiceSubsystem subsystem) =>
        subsystem == PortalInvoiceSubsystem.Pos ? "máy tính tiền" : "hóa đơn thường";

    private sealed class Totals
    {
        public int Invoices { get; set; }

        public int Json { get; set; }

        public int XmlFiles { get; set; }

        public int WithoutXml { get; set; }

        public int Failed { get; set; }
    }

    /// <summary>Writes the CAPTCHA to a file the user can open, then waits for the characters.</summary>
    private sealed class FileCaptchaPrompter(string directory) : ICaptchaAnswerPrompter
    {
        private int _count;

        public Task<string?> AskAsync(PortalCaptchaChallenge challenge, PortalCaptchaAskReason reason, CancellationToken cancellationToken)
        {
            _count++;
            var path = Path.Combine(directory, $"captcha-{_count:00}.svg");
            File.WriteAllText(path, challenge.Svg, Encoding.UTF8);
            Console.WriteLine($"   Cổng thuế từ chối mã tự động ({reason}). Mở ảnh rồi nhập mã: {path}");
            Console.Write("   Mã xác nhận (Enter để bỏ qua): ");
            var typed = Console.ReadLine();
            return Task.FromResult(string.IsNullOrWhiteSpace(typed) ? null : typed.Trim());
        }
    }

    private sealed record Options(
        string TaxCode,
        string Username,
        string Password,
        DateOnly From,
        DateOnly To,
        string OutputDirectory,
        int PageSize,
        IReadOnlyList<PortalInvoiceDirection> Directions)
    {
        public string JsonDirectory => Path.Combine(OutputDirectory, "json");

        public string XmlDirectory => Path.Combine(OutputDirectory, "xml");

        public static bool TryParse(string[] args, out Options options, out string error)
        {
            options = null!;
            error = string.Empty;

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var purchase = false;
            var sale = false;
            for (var i = 1; i < args.Length; i++)
            {
                var argument = args[i];
                if (argument is "--purchase" or "--sale")
                {
                    purchase |= argument == "--purchase";
                    sale |= argument == "--sale";
                    continue;
                }

                if (i + 1 >= args.Length)
                {
                    error = $"Thiếu giá trị cho {argument}.";
                    return false;
                }

                values[argument.TrimStart('-')] = args[++i];
            }

            if (!TryValue(values, "mst", out var taxCode))
            {
                error = "Thiếu --mst.";
                return false;
            }

            if (!TryValue(values, "from", out var fromText)
                || !DateOnly.TryParseExact(fromText, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            {
                error = "--from phải là dd/MM/yyyy.";
                return false;
            }

            if (!TryValue(values, "to", out var toText)
                || !DateOnly.TryParseExact(toText, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to))
            {
                error = "--to phải là dd/MM/yyyy.";
                return false;
            }

            if (to < from)
            {
                error = "--to phải sau --from.";
                return false;
            }

            if (!TryValue(values, "out", out var output))
            {
                error = "Thiếu --out.";
                return false;
            }

            var password = values.GetValueOrDefault("password")
                ?? Environment.GetEnvironmentVariable("SLINEBOOK_PORTAL_PASSWORD")
                ?? string.Empty;
            if (password.Length == 0)
            {
                error = "Thiếu mật khẩu: dùng --password hoặc biến môi trường SLINEBOOK_PORTAL_PASSWORD.";
                return false;
            }

            var pageSize = values.TryGetValue("page-size", out var sizeText)
                && int.TryParse(sizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var size)
                    ? Math.Clamp(size, 1, 100)
                    : 50;

            var directions = new List<PortalInvoiceDirection>();
            if (purchase || !sale)
            {
                directions.Add(PortalInvoiceDirection.Purchase);
            }

            if (sale || !purchase)
            {
                directions.Add(PortalInvoiceDirection.Sale);
            }

            options = new Options(
                taxCode.Trim(),
                values.GetValueOrDefault("username") ?? taxCode.Trim(),
                password,
                from,
                to,
                Path.GetFullPath(output),
                pageSize,
                directions);
            return true;
        }

        private static bool TryValue(Dictionary<string, string> values, string key, out string value) =>
            values.TryGetValue(key, out value!) && !string.IsNullOrWhiteSpace(value);
    }
}
