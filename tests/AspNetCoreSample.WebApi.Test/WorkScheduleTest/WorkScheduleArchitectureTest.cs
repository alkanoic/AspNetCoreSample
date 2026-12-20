using System.Reflection;
using System.Text.RegularExpressions;

using AspNetCoreSample.DataModel.Models;
using AspNetCoreSample.WebApi.Features.WorkSchedules;

using NetArchTest.Rules;

namespace AspNetCoreSample.WebApi.Test.WorkScheduleTest;

/// <summary>
/// 勤務予定(縦割りの機能単位)のアーキテクチャ規約を検査する。
/// 依存方向と型の規約はアセンブリ(NetArchTest)で、コードの書き方(生 SQL・更新の置き場所)はソースで検査する。
/// </summary>
public sealed partial class WorkScheduleArchitectureTest
{
    private const string FeatureNamespace = "AspNetCoreSample.WebApi.Features.WorkSchedules";

    private static readonly Assembly WebApi = typeof(RegisterWorkScheduleHandler).Assembly;

    private static PredicateList FeatureTypes() =>
        Types.InAssembly(WebApi).That().ResideInNamespaceStartingWith(FeatureNamespace);

    private static void AssertNoFailures(NetArchTest.Rules.TestResult result, string rule)
    {
        Assert.True(result.IsSuccessful, $"{rule}\n違反: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    [Fact]
    public void Controller以外はWebレイヤー_MVC_に依存しない()
    {
        var result = FeatureTypes()
            .And().DoNotHaveNameEndingWith("Controller")
            .And().DoNotHaveNameEndingWith("FilterAttribute")
            .And().DoNotHaveNameEndingWith("Request")
            .ShouldNot().HaveDependencyOn("Microsoft.AspNetCore.Mvc")
            .GetResult();

        AssertNoFailures(result, "Handler / Query / Validator / Loader / Saver は MVC に依存しない");
    }

    [Fact]
    public void 機能は既存のControllersや他機能のサービスに依存しない()
    {
        var result = FeatureTypes()
            .ShouldNot().HaveDependencyOnAny(
                "AspNetCoreSample.WebApi.Controllers",
                "AspNetCoreSample.WebApi.Services",
                "AspNetCoreSample.WebApi.Hubs")
            .GetResult();

        AssertNoFailures(result, "Features は Controllers / Services / Hubs に依存しない");
    }

    [Fact]
    public void QueryはSaverとHandlerに依存しない_参照系は更新しない()
    {
        var result = FeatureTypes()
            .And().HaveNameEndingWith("Query")
            .ShouldNot().HaveDependencyOnAny(FeatureNamespace + ".WorkScheduleSaver", "Handler")
            .GetResult();

        AssertNoFailures(result, "Query は更新系(Saver / Handler)に依存しない");
    }

    [Fact]
    public void HandlerはQueryに依存しない()
    {
        var result = FeatureTypes()
            .And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny(
                FeatureNamespace + ".GetWorkScheduleQuery",
                FeatureNamespace + ".ListWorkSchedulesQuery")
            .GetResult();

        AssertNoFailures(result, "更新系の Handler は参照系の Query を使わない");
    }

    [Fact]
    public void ValidatorはSaverとHandlerに依存しない()
    {
        var result = FeatureTypes()
            .And().HaveNameEndingWith("Validator")
            .ShouldNot().HaveDependencyOnAny(FeatureNamespace + ".WorkScheduleSaver", "Handler")
            .GetResult();

        AssertNoFailures(result, "Validator は更新しない");
    }

    [Theory]
    [InlineData("Handler")]
    [InlineData("Query")]
    [InlineData("Validator")]
    [InlineData("Loader")]
    [InlineData("Saver")]
    public void 継承を前提にしない型はsealed(string suffix)
    {
        var result = FeatureTypes()
            .And().HaveNameEndingWith(suffix)
            .Should().BeSealed()
            .GetResult();

        AssertNoFailures(result, $"{suffix} は sealed にする");
    }

    [Fact]
    public void Queryの戻り値にEntityを含めない_射影した読み取りモデルだけを返す()
    {
        var entityNamespace = typeof(WorkSchedule).Namespace!;
        var queries = WebApi.GetTypes().Where(t => t.Namespace == FeatureNamespace && t.Name.EndsWith("Query", StringComparison.Ordinal));

        foreach (var query in queries)
        {
            foreach (var method in query.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var leaked = Flatten(method.ReturnType).Where(t => t.Namespace == entityNamespace).ToList();
                Assert.True(leaked.Count == 0, $"{query.Name}.{method.Name} が Entity を返しています: {string.Join(", ", leaked.Select(t => t.Name))}");
            }
        }
    }

    [Fact]
    public void 機能のソースに生SQLを書かない()
    {
        foreach (var (path, text) in FeatureSources())
        {
            var found = RawSql().Matches(text).Select(m => m.Value).Distinct().ToList();
            Assert.True(found.Count == 0, $"{Path.GetFileName(path)} に生 SQL / 直接のDB操作があります: {string.Join(", ", found)}。EF Core の LINQ と ExecuteUpdate / ExecuteDelete を使ってください");
        }
    }

    [Fact]
    public void DBの更新はSaverだけが行う()
    {
        foreach (var (path, text) in FeatureSources().Where(s => !s.Path.EndsWith("Saver.cs", StringComparison.Ordinal)))
        {
            var found = Write().Matches(text).Select(m => m.Value).Distinct().ToList();
            Assert.True(found.Count == 0, $"{Path.GetFileName(path)} が Saver 以外で DB を更新しています: {string.Join(", ", found)}");
        }
    }

    [Fact]
    public void 参照系の射影クエリはAsNoTrackingを使う()
    {
        foreach (var (path, text) in FeatureSources().Where(s => s.Path.EndsWith("Query.cs", StringComparison.Ordinal)))
        {
            Assert.Contains("AsNoTracking()", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void 操作フォルダの型は対応する操作の命名規約に従う()
    {
        // OP-WRK-00x フォルダには「Command / Validator / Handler」の 3 点が揃う(参照系は Query)
        var operationDirs = FeatureDirectory().GetDirectories("OP-WRK-*");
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

    private static IEnumerable<(string Path, string Text)> FeatureSources() =>
        FeatureDirectory().EnumerateFiles("*.cs", SearchOption.AllDirectories)
            .Select(f => (f.FullName, File.ReadAllText(f.FullName)));

    private static DirectoryInfo FeatureDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var features = Path.Combine(dir.FullName, "src", "AspNetCoreSample.WebApi", "Features", "WorkSchedules");
            if (Directory.Exists(features))
            {
                return new DirectoryInfo(features);
            }
        }

        throw new DirectoryNotFoundException("Features/WorkSchedules が見つかりません");
    }

    [GeneratedRegex(@"\b(FromSql\w*|SqlQuery\w*|ExecuteSql\w*|NpgsqlCommand|NpgsqlConnection|DbCommand|CreateCommand|CommandText|Dapper)\b")]
    private static partial Regex RawSql();

    [GeneratedRegex(@"\b(SaveChanges\w*|ExecuteUpdate\w*|ExecuteDelete\w*|AddRange|\.Add\(|\.Remove\(|RemoveRange|\.Update\()")]
    private static partial Regex Write();
}
