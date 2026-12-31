namespace AspNetCoreSample.WebApi.Features.WorkTimes;

/// <summary>保存済みの、ある勤務日の時間帯。前後の日との重なりを調べるために使う。</summary>
public sealed record WorkTimeRange(DateOnly WorkDate, int StartMinutes, int EndMinutes)
{
    /// <summary><paramref name="workDate"/> の start〜end と重なるか。終了=開始の隣接は重なりとみなさない。</summary>
    public bool Overlaps(DateOnly workDate, WorkTime start, WorkTime end)
    {
        // 相手の勤務日の 0:00 からの分数を、workDate の 0:00 からの分数に直して比べる
        var offset = (WorkDate.DayNumber - workDate.DayNumber) * WorkTime.MinutesPerDay;
        return start.Minutes < EndMinutes + offset && StartMinutes + offset < end.Minutes;
    }

    /// <summary>重なる可能性がある勤務日の範囲(前の日から次の日まで)。登録できる時刻が翌日の 5:00 までのため、2 日以上離れた日とは重ならない。</summary>
    public static (DateOnly From, DateOnly To) AdjacentDays(DateOnly workDate) => (
        workDate == DateOnly.MinValue ? workDate : workDate.AddDays(-1),
        workDate == DateOnly.MaxValue ? workDate : workDate.AddDays(1));
}
