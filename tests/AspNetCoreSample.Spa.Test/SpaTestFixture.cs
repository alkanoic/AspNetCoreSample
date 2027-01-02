using System.Diagnostics;

namespace AspNetCoreSample.Spa.Test;

// WebAPI（Testcontainers + Kestrel）と SPA（Nuxt ビルドを本番サーバーで配信）をまとめて起動し、同じフィクスチャで寿命を管理する。
// Nuxt の dev サーバーは初回アクセス時に Vite の依存関係最適化でページを再読み込みし、
// ログイン中のリクエストが中断されることがあるため、テストではビルド済みの成果物を配信する。
public sealed class SpaTestFixture : IAsyncLifetime
{
    private readonly WebApplicationFactoryFixture<Program> _webFactory = new();
    private readonly object _logLock = new();
    private Process? _spaProcess;
    private StreamWriter? _spaLog;

    public string WebApiUrl => _webFactory.HostUrl;

    public string SpaUrl { get; } = "http://localhost:3000";

    public static HttpClient CreateWebApiClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };

        return new HttpClient(handler);
    }

    /// <summary>
    /// 画面のテストで使う従業員を DB に作り、採番した Id を返す。従業員番号は「SPA-Id」にする。loginUserName を渡すと、そのユーザーの本人にする。
    /// ログインユーザーと結び付く従業員は 1 人だけのため、ほかのテストが作った結び付きは外す。
    /// </summary>
    public async Task<int> CreateEmployeeAsync(string name, string? loginUserName = null)
    {
        await using var connection = _webFactory.DbConnection;
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE employee SET login_user_name = NULL WHERE login_user_name = @loginUserName; "
            + "WITH n AS (SELECT nextval(pg_get_serial_sequence('employee', 'id')) AS id) "
            + "INSERT INTO employee (id, employee_number, employee_name, login_user_name, row_version, create_at, create_user, update_at, update_user) OVERRIDING SYSTEM VALUE "
            + "SELECT id, 'SPA-' || id, @name, @loginUserName, 1, now(), 'spa-test', now(), 'spa-test' FROM n RETURNING id";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "name";
        parameter.Value = name;
        command.Parameters.Add(parameter);
        var login = command.CreateParameter();
        login.ParameterName = "loginUserName";
        login.DbType = System.Data.DbType.String;
        login.Value = (object?)loginUserName ?? DBNull.Value;
        command.Parameters.Add(login);
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>従業員の退職日を登録する。</summary>
    public Task RetireEmployeeAsync(int employeeId, DateOnly retirementDate) => ExecuteForEmployeeAsync(
        $"UPDATE employee SET retirement_date = '{retirementDate:yyyy-MM-dd}' WHERE id = @employeeId", employeeId);

    /// <summary>別のユーザーが先に更新した状態を作る。従業員の row_version を進める。</summary>
    public Task AdvanceEmployeeRowVersionAsync(int employeeId) => ExecuteForEmployeeAsync(
        "UPDATE employee SET row_version = row_version + 1 WHERE id = @employeeId", employeeId);

    /// <summary>ログインユーザーと従業員の結び付きを外す。</summary>
    public async Task UnlinkEmployeesAsync(string loginUserName)
    {
        await using var connection = _webFactory.DbConnection;
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE employee SET login_user_name = NULL WHERE login_user_name = @loginUserName";
        var login = command.CreateParameter();
        login.ParameterName = "loginUserName";
        login.Value = loginUserName;
        command.Parameters.Add(login);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>firstDate から 1 日ずつ count 件の勤務予定(明細なし)を作る。最後の 1 件は確定、ほかは下書きにする。</summary>
    public Task CreateWorkSchedulesAsync(int employeeId, DateOnly firstDate, int count) => ExecuteForEmployeeAsync(
        "INSERT INTO work_schedule (employee_id, work_date, status, row_version, create_at, create_user, update_at, update_user) "
        + $"SELECT @employeeId, DATE '{firstDate:yyyy-MM-dd}' + n, CASE WHEN n = {count - 1} THEN 'Confirmed' ELSE 'Draft' END, 1, now(), 'spa-test', now(), 'spa-test' "
        + $"FROM generate_series(0, {count - 1}) AS n",
        employeeId,
        count);

    /// <summary>
    /// firstDate から 1 日ずつ count 件の勤務実績(明細なし、差異区分は予定外)を作る。最後の 1 件は確定、ほかは入力中にする。
    /// </summary>
    public Task CreateWorkActualsAsync(int employeeId, DateOnly firstDate, int count) => ExecuteForEmployeeAsync(
        "INSERT INTO work_actual (employee_id, work_date, status, difference_type, row_version, create_at, create_user, update_at, update_user) "
        + $"SELECT @employeeId, DATE '{firstDate:yyyy-MM-dd}' + n, CASE WHEN n = {count - 1} THEN 'Confirmed' ELSE 'InProgress' END, 'Unscheduled', 1, now(), 'spa-test', now(), 'spa-test' "
        + $"FROM generate_series(0, {count - 1}) AS n",
        employeeId,
        count);

    /// <summary>勤務実績(確定、明細なし)を 1 件作り、採番した Id を返す。</summary>
    public async Task<int> CreateWorkActualAsync(int employeeId, DateOnly workDate)
    {
        await CreateWorkActualsAsync(employeeId, workDate, 1);
        await using var connection = _webFactory.DbConnection;
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT id FROM work_actual WHERE employee_id = {employeeId}";
        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>従業員の勤務実績の理由が、DB に保存されるまで待つ。</summary>
    public async Task WaitForWorkActualReasonAsync(int employeeId, string reason)
    {
        for (var i = 0; i < 50; i++)
        {
            await using var connection = _webFactory.DbConnection;
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT reason FROM work_actual WHERE employee_id = {employeeId}";
            if (await command.ExecuteScalarAsync() as string == reason)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"理由が保存されませんでした: {reason}");
    }

    /// <summary>従業員の勤務実績を確定にする。</summary>
    public Task ConfirmWorkActualAsync(int employeeId) => ExecuteForEmployeeAsync(
        "UPDATE work_actual SET status = 'Confirmed', confirmed_at = now(), confirmed_by = 'spa-test' WHERE employee_id = @employeeId", employeeId);

    /// <summary>従業員の勤務予定を確定にする。</summary>
    public Task ConfirmWorkScheduleAsync(int employeeId) => ExecuteForEmployeeAsync(
        "UPDATE work_schedule SET status = 'Confirmed', confirmed_at = now(), confirmed_by = 'spa-test' WHERE employee_id = @employeeId", employeeId);

    /// <summary>従業員の勤務予定を参照する勤務実績(入力中)を作る。勤務予定が 1 件だけあること。</summary>
    public Task CreateWorkActualForScheduleAsync(int employeeId) => ExecuteForEmployeeAsync(
        "INSERT INTO work_actual (employee_id, work_date, work_schedule_id, status, difference_type, row_version, create_at, create_user, update_at, update_user) "
        + "SELECT employee_id, work_date, id, 'InProgress', 'Insufficient', 1, now(), 'spa-test', now(), 'spa-test' FROM work_schedule WHERE employee_id = @employeeId",
        employeeId);

    /// <summary>確定済みの勤務予定(9:00-12:00)を作る。</summary>
    public Task CreateConfirmedWorkScheduleAsync(int employeeId, DateOnly workDate) => ExecuteForEmployeeAsync(
        "WITH s AS (INSERT INTO work_schedule (employee_id, work_date, status, confirmed_at, confirmed_by, row_version, create_at, create_user, update_at, update_user) "
        + $"VALUES (@employeeId, '{workDate:yyyy-MM-dd}', 'Confirmed', now(), 'spa-test', 1, now(), 'spa-test', now(), 'spa-test') RETURNING id) "
        + "INSERT INTO work_schedule_detail (work_schedule_id, start_minutes, end_minutes, create_at, create_user, update_at, update_user) "
        + "SELECT id, 9 * 60, 12 * 60, now(), 'spa-test', now(), 'spa-test' FROM s",
        employeeId);

    /// <summary>別のユーザーが先に更新した状態を作る。従業員の勤務予定の row_version を進める。</summary>
    public Task AdvanceWorkScheduleRowVersionAsync(int employeeId) => ExecuteForEmployeeAsync(
        "UPDATE work_schedule SET row_version = row_version + 1 WHERE employee_id = @employeeId", employeeId);

    /// <summary>別のユーザーが先に更新した状態を作る。従業員の勤務実績の row_version を進める。</summary>
    public Task AdvanceWorkActualRowVersionAsync(int employeeId) => ExecuteForEmployeeAsync(
        "UPDATE work_actual SET row_version = row_version + 1 WHERE employee_id = @employeeId", employeeId);

    /// <summary>SQL を実行し、影響した行数を確かめる。</summary>
    private async Task ExecuteForEmployeeAsync(string sql, int employeeId, int expectedRows = 1)
    {
        await using var connection = _webFactory.DbConnection;
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var parameter = command.CreateParameter();
        parameter.ParameterName = "employeeId";
        parameter.Value = employeeId;
        command.Parameters.Add(parameter);
        Assert.Equal(expectedRows, await command.ExecuteNonQueryAsync());
    }

    public async ValueTask InitializeAsync()
    {
        await ((IAsyncLifetime)_webFactory).InitializeAsync();
        _webFactory.CreateDefaultClient();

        var logDir = Path.Combine(AppContext.BaseDirectory, "spa-logs");
        Directory.CreateDirectory(logDir);
        _spaLog = File.AppendText(Path.Combine(logDir, "nuxt.log"));
        _spaLog.AutoFlush = true;

        var nuxtDir = FindNuxtDir();
        await BuildNuxtAsync(nuxtDir);

        var startInfo = new ProcessStartInfo
        {
            FileName = "node",
            Arguments = ".output/server/index.mjs",
            WorkingDirectory = nuxtDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment["HOST"] = "0.0.0.0";
        startInfo.Environment["PORT"] = "3000";
        startInfo.Environment["API_BASE_URL"] = WebApiUrl;
        startInfo.Environment["NUXT_PUBLIC_API_BASE_URL"] = WebApiUrl;
        startInfo.Environment["NUXT_PUBLIC_KEYCLOAK_URL"] = _webFactory.KeycloakBaseAddress;

        _spaProcess = Process.Start(startInfo) ?? throw new InvalidOperationException("Nuxt の起動に失敗しました。");
        _spaProcess.OutputDataReceived += (_, e) => WriteLog(e.Data);
        _spaProcess.ErrorDataReceived += (_, e) => WriteLog(e.Data);
        _spaProcess.BeginOutputReadLine();
        _spaProcess.BeginErrorReadLine();

        await WaitForReadyAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_spaProcess is { HasExited: false })
            {
                _spaProcess.Kill(entireProcessTree: true);
                await _spaProcess.WaitForExitAsync();
            }
        }
        catch (InvalidOperationException)
        {
            // 終了済み
        }
        finally
        {
            _spaProcess?.Dispose();
            _spaProcess = null;
            _spaLog?.Dispose();
            _spaLog = null;
        }

        await _webFactory.DisposeAsync();
    }

    private async Task BuildNuxtAsync(string nuxtDir)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "pnpm",
            Arguments = "build",
            WorkingDirectory = nuxtDir,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.Environment["API_BASE_URL"] = WebApiUrl;
        startInfo.Environment["NUXT_PUBLIC_KEYCLOAK_URL"] = _webFactory.KeycloakBaseAddress;

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Nuxt のビルドを開始できませんでした。");
        process.OutputDataReceived += (_, e) => WriteLog(e.Data);
        process.ErrorDataReceived += (_, e) => WriteLog(e.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Nuxt のビルドに失敗しました。(exit code: {process.ExitCode})");
        }
    }

    private void WriteLog(string? data)
    {
        if (data == null)
        {
            return;
        }

        lock (_logLock)
        {
            _spaLog?.WriteLine(data);
        }
    }

    private async Task WaitForReadyAsync()
    {
        using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var deadline = DateTimeOffset.UtcNow.AddMinutes(8);

        while (true)
        {
            try
            {
                using var response = await httpClient.GetAsync($"{SpaUrl}/login");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException)
            {
                // 起動待ち
            }
            catch (TaskCanceledException)
            {
                // 起動待ち
            }

            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException($"Nuxt が起動しませんでした。({SpaUrl})");
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    private static string FindNuxtDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "NuxtSample");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("src/NuxtSample が見つかりません。");
    }
}
