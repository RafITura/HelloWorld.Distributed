using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace HelloWorld.ReadSide.QueryApi.Queries;

/// <summary>
/// The position of the last greeting on a page. Clients treat it as opaque text. It holds nothing secret
/// and is only ever used as query parameters, so it does not need a signature.
/// </summary>
internal sealed record PageCursor(string Sort, DateTimeOffset Time, Guid Id)
{
    public string Encode() => Base64Url.EncodeToString(
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Sort}|{Time.UtcTicks}|{Id:N}")));

    public static bool TryDecode(string text, [NotNullWhen(true)] out PageCursor? cursor)
    {
        cursor = null;

        if (!Base64Url.IsValid(text))
        {
            return false;
        }

        if (Encoding.UTF8.GetString(Base64Url.DecodeFromChars(text)).Split('|') is not [var sort, var ticksText, var idText]
            || !long.TryParse(ticksText, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || ticks > DateTimeOffset.MaxValue.UtcTicks
            || !Guid.TryParseExact(idText, "N", out var id))
        {
            return false;
        }

        cursor = new PageCursor(sort, new DateTimeOffset(ticks, TimeSpan.Zero), id);
        return true;
    }
}
