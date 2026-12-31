using System.Text.Json;

using AspNetCoreSample.WebApi.Features.WorkTimes;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 勤務の時刻の書き方。24 時を超える時刻を、文字列と相互に変換する。
/// </summary>
public sealed class WorkTimeTest
{
    [Theory]
    [InlineData("0:00", 0, "00:00")]
    [InlineData("9:05", 545, "09:05")]
    [InlineData("24:00", 1440, "24:00")]
    [InlineData("29:00", 1740, "29:00")]
    public void 時と分を読み書きする(string text, int minutes, string written)
    {
        var time = JsonSerializer.Deserialize<WorkTime>($"\"{text}\"");

        Assert.Equal(minutes, time.Minutes);
        Assert.Equal($"\"{written}\"", JsonSerializer.Serialize(time));
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"9\"")]
    [InlineData("\"9:60\"")]
    [InlineData("\"-1:00\"")]
    [InlineData("\"100:00\"")]
    [InlineData("\"09:00:00\"")]
    [InlineData("\"09:00\\n\"")]
    [InlineData("540")]
    [InlineData("null")]
    public void 書き方が違えばエラーにする(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WorkTime>(json));
    }
}
