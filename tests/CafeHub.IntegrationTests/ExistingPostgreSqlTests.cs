using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

namespace CafeHub.IntegrationTests
{
    [Collection(IntegrationTestCollection.Name)]
    public sealed class ExistingPostgreSqlTests(CafeHubAppFixture fixture)
    {
        private const int ExistingPostgreSqlTestCount = 21;

        [Fact]
        public async Task ExistingSkippedPostgreSqlUnitTestsRunAgainstTheDisposableContainer()
        {
            var repositoryRoot = FindRepositoryRoot();
            var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))
                .Parent?.Name ?? "Release";
            var resultsDirectory = Directory.CreateTempSubdirectory("cafehub-task47-");
            try
            {
                var unitTestsProject = Path.Combine(
                    repositoryRoot,
                    "tests",
                    "CafeHub.UnitTests",
                    "CafeHub.UnitTests.csproj");
                var unitTestsAssembly = Path.Combine(
                    repositoryRoot,
                    "tests",
                    "CafeHub.UnitTests",
                    "bin",
                    configuration,
                    "net10.0",
                    "CafeHub.UnitTests.dll");

                var startInfo = new ProcessStartInfo("dotnet")
                {
                    WorkingDirectory = repositoryRoot,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                startInfo.ArgumentList.Add("test");
                startInfo.ArgumentList.Add(unitTestsProject);
                startInfo.ArgumentList.Add("--configuration");
                startInfo.ArgumentList.Add(configuration);
                if (File.Exists(unitTestsAssembly))
                {
                    startInfo.ArgumentList.Add("--no-build");
                }

                startInfo.ArgumentList.Add("--filter");
                startInfo.ArgumentList.Add("FullyQualifiedName~PostgreSql");
                startInfo.ArgumentList.Add("--logger");
                startInfo.ArgumentList.Add("trx;LogFileName=task47.trx");
                startInfo.ArgumentList.Add("--results-directory");
                startInfo.ArgumentList.Add(resultsDirectory.FullName);
                foreach (var variableName in fixture.TestEnvironmentVariableNames)
                {
                    startInfo.Environment.Remove(variableName);
                }
                startInfo.Environment["CAFEHUB_TASK47_DISPOSABLE_POSTGRES"] = fixture.Task47DisposableConnectionString;

                using var process = Process.Start(startInfo)
                    ?? throw new InvalidOperationException("Failed to start the PostgreSQL unit test process.");
                var standardOutput = process.StandardOutput.ReadToEndAsync();
                var standardError = process.StandardError.ReadToEndAsync();

                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                    throw new TimeoutException("The PostgreSQL unit test process did not finish within 10 minutes.");
                }

                var output = await standardOutput + Environment.NewLine + await standardError;
                Assert.True(process.ExitCode == 0, output);

                var trxPath = Path.Combine(resultsDirectory.FullName, "task47.trx");
                Assert.True(File.Exists(trxPath), output);
                var counters = XDocument.Load(trxPath).Descendants()
                    .Single(element => element.Name.LocalName == "Counters");
                var total = ReadCounter(counters, "total");
                var executed = ReadCounter(counters, "executed");
                var passed = ReadCounter(counters, "passed");
                var failed = ReadCounter(counters, "failed");

                Assert.True(
                    total >= ExistingPostgreSqlTestCount,
                    $"Expected at least {ExistingPostgreSqlTestCount} PostgreSQL tests but discovered {total}.{Environment.NewLine}{output}");
                Assert.Equal(0, failed);
                Assert.Equal(total, executed);
                Assert.Equal(total, passed);
            }
            finally
            {
                resultsDirectory.Delete(recursive: true);
            }
        }

        private static int ReadCounter(XElement counters, string name)
        {
            var value = counters.Attribute(name)?.Value
                ?? throw new InvalidOperationException($"The TRX counters did not contain '{name}'.");
            return int.Parse(value, CultureInfo.InvariantCulture);
        }

        private static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
                 directory is not null;
                 directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "CafeHub.Backend.sln")))
                {
                    return directory.FullName;
                }
            }

            throw new InvalidOperationException("Could not locate the repository root from the test output directory.");
        }
    }
}
