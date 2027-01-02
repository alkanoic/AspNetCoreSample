using System.Reflection;
using System.Text.RegularExpressions;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.Employees;
using AspNetCoreSample.WebApi.Features.WorkActuals;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

using NetArchTest.Rules;

namespace AspNetCoreSample.WebApi.Test;

/// <summary>
/// 縦割りの機能単位(Features 配下の塊)のアーキテクチャ規約を検査する。すべての塊に同じ規約を適用する。
/// 依存方向と型の規約はアセンブリ(NetArchTest)で、コードの書き方(生 SQL・更新の置き場所)はソースで検査する。
/// </summary>
public sealed partial class FeatureArchitectureTest
{
    private static readonly Assembly WebApi = typeof(RegisterWorkScheduleHandler).Assembly;

    /// <summary>機能名 → (名前空間, 型名の接頭辞)。Features/ の同名フォルダがソースの場所。</summary>
    private static readonly Dictionary<string, (string Namespace, string Prefix)> Features = new()
    {
        ["Employees"] = (typeof(RegisterEmployeeHandler).Namespace!, "Employee"),
        ["WorkSchedules"] = (typeof(RegisterWorkScheduleHandler).Namespace!, "WorkSchedule"),
        ["WorkActuals"] = (typeof(RegisterWorkActualHandler).Namespace!, "WorkActual"),
    };

    public static TheoryData<string> FeatureNames() => [.. Features.Keys];

    private static PredicateList FeatureTypes(string feature) =>
        Types.InAssembly(WebApi).That().ResideInNamespaceStartingWith(Features[feature].Namespace);

    private static IEnumerable<Type> FeatureQueryTypes(string feature) =>
        WebApi.GetTypes().Where(t => t.Namespace == Features[feature].Namespace && t.Name.EndsWith("Query", StringComparison.Ordinal));

    private static void AssertNoFailures(NetArchTest.Rules.TestResult result, string rule)
    {
        Assert.True(result.IsSuccessful, $"{rule}\n違反: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void 機能はMVCに依存しない_Minimal_APIで実装する(string feature)
    {
        var result = FeatureTypes(feature)
            .ShouldNot().HaveDependencyOn("Microsoft.AspNetCore.Mvc")
            .GetResult();

        AssertNoFailures(result, "Endpoints / Handler / Query / Validator / Loader / Saver は MVC に依存しない");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void 機能は既存のControllersや旧サービスに依存しない(string feature)
    {
        var result = FeatureTypes(feature)
            .ShouldNot().HaveDependencyOnAny(
                "AspNetCoreSample.WebApi.Controllers",
                "AspNetCoreSample.WebApi.Services",
                "AspNetCoreSample.WebApi.Hubs")
            .GetResult();

        AssertNoFailures(result, "Features は Controllers / Services / Hubs に依存しない");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void QueryはSaverとHandlerに依存しない_参照系は更新しない(string feature)
    {
        var (ns, prefix) = Features[feature];
        var result = FeatureTypes(feature)
            .And().HaveNameEndingWith("Query")
            .ShouldNot().HaveDependencyOnAny($"{ns}.{prefix}Saver", "Handler")
            .GetResult();

        AssertNoFailures(result, "Query は更新系(Saver / Handler)に依存しない");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void HandlerはQueryに依存しない(string feature)
    {
        var result = FeatureTypes(feature)
            .And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny(FeatureQueryTypes(feature).Select(t => t.FullName!).ToArray())
            .GetResult();

        AssertNoFailures(result, "更新系の Handler は参照系の Query を使わない");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void ValidatorはSaverとHandlerに依存しない(string feature)
    {
        var (ns, prefix) = Features[feature];
        var result = FeatureTypes(feature)
            .And().HaveNameEndingWith("Validator")
            .ShouldNot().HaveDependencyOnAny($"{ns}.{prefix}Saver", "Handler")
            .GetResult();

        AssertNoFailures(result, "Validator は更新しない");
    }

    [Fact]
    public void 勤務実績は勤務予定を更新する型に依存しない()
    {
        // 勤務実績は予定を参照するのみで更新しない(AGG-WRK-002)。予定の Saver / Handler / Loader には依存しない
        var result = FeatureTypes("WorkActuals")
            .ShouldNot().HaveDependencyOnAny(
                $"{Features["WorkSchedules"].Namespace}.WorkScheduleSaver",
                $"{Features["WorkSchedules"].Namespace}.WorkScheduleLoader",
                $"{Features["WorkSchedules"].Namespace}.RegisterWorkScheduleHandler")
            .GetResult();

        AssertNoFailures(result, "勤務実績は勤務予定を更新する型に依存しない");
    }

    [Theory]
    [InlineData("Employees", "Handler")]
    [InlineData("Employees", "Query")]
    [InlineData("Employees", "Validator")]
    [InlineData("Employees", "Loader")]
    [InlineData("Employees", "Saver")]
    [InlineData("WorkSchedules", "Handler")]
    [InlineData("WorkSchedules", "Query")]
    [InlineData("WorkSchedules", "Validator")]
    [InlineData("WorkSchedules", "Loader")]
    [InlineData("WorkSchedules", "Saver")]
    [InlineData("WorkSchedules", "Lock")]
    [InlineData("WorkActuals", "Handler")]
    [InlineData("WorkActuals", "Query")]
    [InlineData("WorkActuals", "Validator")]
    [InlineData("WorkActuals", "Loader")]
    [InlineData("WorkActuals", "Saver")]
    public void 継承を前提にしない型はsealed(string feature, string suffix)
    {
        var result = FeatureTypes(feature)
            .And().HaveNameEndingWith(suffix)
            .Should().BeSealed()
            .GetResult();

        AssertNoFailures(result, $"{suffix} は sealed にする");
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void Queryの戻り値にEntityを含めない_射影した読み取りモデルだけを返す(string feature)
    {
        var entityNamespace = typeof(WorkSchedule).Namespace!;
        var queries = FeatureQueryTypes(feature).ToList();
        Assert.NotEmpty(queries);

        foreach (var query in queries)
        {
            foreach (var method in query.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var leaked = Flatten(method.ReturnType).Where(t => t.Namespace == entityNamespace).ToList();
                Assert.True(leaked.Count == 0, $"{query.Name}.{method.Name} が Entity を返しています: {string.Join(", ", leaked.Select(t => t.Name))}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void 機能のソースに生SQLを書かない(string feature)
    {
        foreach (var (path, text) in FeatureSources(feature))
        {
            // 行ロック(FOR SHARE / FOR UPDATE)は LINQ で書けないため、Lock だけはパラメーター化される FromSql を使える
            var isLock = path.EndsWith("Lock.cs", StringComparison.Ordinal);
            var found = RawSql().Matches(text).Select(m => m.Value).Where(v => !(isLock && v == "FromSql")).Distinct().ToList();
            Assert.True(found.Count == 0, $"{Path.GetFileName(path)} に生 SQL / 直接のDB操作があります: {string.Join(", ", found)}。EF Core の LINQ と ExecuteUpdate / ExecuteDelete を使ってください");
        }
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void DBの更新はSaverだけが行う(string feature)
    {
        foreach (var (path, text) in FeatureSources(feature).Where(s => !s.Path.EndsWith("Saver.cs", StringComparison.Ordinal)))
        {
            var found = Write().Matches(text).Select(m => m.Value).Distinct().ToList();
            Assert.True(found.Count == 0, $"{Path.GetFileName(path)} が Saver 以外で DB を更新しています: {string.Join(", ", found)}");
        }
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void 参照系の射影クエリはAsNoTrackingを使う(string feature)
    {
        var queries = FeatureSources(feature).Where(s => s.Path.EndsWith("Query.cs", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(queries);
        foreach (var (_, text) in queries)
        {
            Assert.Contains("AsNoTracking()", text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(FeatureNames))]
    public void 操作フォルダの型は対応する操作の命名規約に従う(string feature)
    {
        // OP-xxx-nnn フォルダには「Command / Validator / Handler」の 3 点が揃う(参照系は Query)
        var operationDirs = FeatureDirectory(feature).GetDirectories("OP-*");
        Assert.NotEmpty(operationDirs);
        foreach (var dir in operationDirs)
        {
            var names = dir.GetFiles("*.cs").Select(f => f.Name).ToList();
            var isCommand = names.Any(n => n.EndsWith("Command.cs", StringComparison.Ordinal));
            var isQuery = names.Any(n => n.EndsWith("Query.cs", StringComparison.Ordinal));
            Assert.True(isCommand ^ isQuery, $"{dir.Name} は更新系(Command)か参照系(Query)のどちらか一方にする");
            if (isCommand)
            {
                Assert.Contains(names, n => n.EndsWith("Validator.cs", StringComparison.Ordinal));
                Assert.Contains(names, n => n.EndsWith("Handler.cs", StringComparison.Ordinal));
            }
        }
    }

    private static IEnumerable<Type> Flatten(Type type)
    {
        yield return type;
        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments().SelectMany(Flatten))
            {
                yield return argument;
            }
        }
    }

    private static IEnumerable<(string Path, string Text)> FeatureSources(string feature) =>
        FeatureDirectory(feature).EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(f => (f.FullName, File.ReadAllText(f.FullName)));

    private static DirectoryInfo FeatureDirectory(string feature)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var features = Path.Combine(dir.FullName, "src", "AspNetCoreSample.WebApi", "Features", feature);
            if (Directory.Exists(features))
            {
                return new DirectoryInfo(features);
            }
        }

        throw new DirectoryNotFoundException($"Features/{feature} が見つかりません");
    }

    [GeneratedRegex(@"\b(FromSql\w*|SqlQuery\w*|ExecuteSql\w*|NpgsqlCommand|NpgsqlConnection|DbCommand|CreateCommand|CommandText|Dapper)\b")]
    private static partial Regex RawSql();

    [GeneratedRegex(@"\b(SaveChanges\w*|ExecuteUpdate\w*|ExecuteDelete\w*|AddRange|\.Add\(|\.Remove\(|RemoveRange|\.Update\()")]
    private static partial Regex Write();
}
