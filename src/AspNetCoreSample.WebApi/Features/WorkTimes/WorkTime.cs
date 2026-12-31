using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace AspNetCoreSample.WebApi.Features.WorkTimes;

/// <summary>
/// 勤務の時刻。勤務日の 0:00 からの分数で表し、翌日の時刻は 24 時を超えて書く(翌 5:00 は 29:00)。
/// API では "HH:mm" の文字列で受け渡す。
/// </summary>
[JsonConverter(typeof(WorkTimeJsonConverter))]
public readonly partial record struct WorkTime(int Minutes) : IComparable<WorkTime>
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>API で受け付ける書き方。秒は書けない。</summary>
    public const string Pattern = "^[0-9]{1,2}:[0-5][0-9]$";

    /// <summary>登録できる最も遅い時刻(翌日の 5:00)。</summary>
    public static readonly WorkTime Latest = At(29, 0);

    public static WorkTime At(int hour, int minute) => new((hour * 60) + minute);

    public static bool TryParse(string? text, out WorkTime time)
    {
        time = default;
        if (text is null || text.EndsWith('\n') || !Format().IsMatch(text))
        {
            return false;
        }

        var parts = text.Split(':');
        time = At(int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
        return true;
    }

    public static WorkTime Parse(string text) =>
        TryParse(text, out var time) ? time : throw new FormatException($"時刻は「時:分」で書いてください: {text}");

    public int CompareTo(WorkTime other) => Minutes.CompareTo(other.Minutes);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Minutes / 60:00}:{Minutes % 60:00}");

    public static bool operator <(WorkTime left, WorkTime right) => left.Minutes < right.Minutes;

    public static bool operator >(WorkTime left, WorkTime right) => left.Minutes > right.Minutes;

    public static bool operator <=(WorkTime left, WorkTime right) => left.Minutes <= right.Minutes;

    public static bool operator >=(WorkTime left, WorkTime right) => left.Minutes >= right.Minutes;

    [GeneratedRegex(Pattern)]
    private static partial Regex Format();
}

/// <summary><see cref="WorkTime"/> を "HH:mm" の文字列で読み書きする。書き方が違えば、本文の形式の誤り(400)にする。</summary>
public sealed class WorkTimeJsonConverter : JsonConverter<WorkTime>
{
    public override WorkTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && WorkTime.TryParse(reader.GetString(), out var time)
            ? time
            : throw new JsonException("時刻は「時:分」で書いてください");

    public override void Write(Utf8JsonWriter writer, WorkTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
