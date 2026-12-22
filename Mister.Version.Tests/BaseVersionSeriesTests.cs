using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using LibGit2Sharp;
using Microsoft.Build.Utilities;
using Xunit;

namespace Mister.Version.Tests
{
    /// <summary>
    /// baseVersion 9.0.0 while the newest project tags are still 8.5.3: unchanged projects keep their last release,
    /// changes count from the project's own last release, and the MSBuild task and the CLI agree.
    /// App references LibB; LibA stands alone.
    /// </summary>
    [Collection("VersionResultCache")]
    public class BaseVersionSeriesTests : IDisposable
    {
        private readonly string _root;
        private readonly Repository _repo;
        private int _day;

        public BaseVersionSeriesTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "mrv-series-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            Repository.Init(_root);
            _repo = new Repository(_root);
            _repo.Refs.UpdateTarget("HEAD", "refs/heads/main");

            foreach (var name in new[] { "LibA", "LibB", "App" })
            {
                var reference = name == "App" ? "<ItemGroup><ProjectReference Include=\"../LibB/LibB.csproj\" /></ItemGroup>" : "";
                Write($"src/{name}/{name}.csproj",
                    "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>" + reference + "</Project>");
                Write($"src/{name}/{name}.cs", $"class {name} {{}}");
            }
            Write("mr-version.yml", "baseVersion: \"9.0.0\"\nprereleaseType: none\ndefaultIncrement: patch\n");
            Commit("init");
        }

        public void Dispose()
        {
            MonoRepoVersionTask.ClearCache();
            _repo.Dispose();
            try
            {
                foreach (var f in Directory.GetFiles(_root, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(_root, true);
            }
            catch
            {
                // best effort
            }
        }

        private void Write(string relative, string content)
        {
            var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
        }

        private void Commit(string message)
        {
            // One day apart: "the newest tag" depends on commit dates
            var signature = new Signature("T", "t@example.invalid", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(_day++));
            Commands.Stage(_repo, "*");
            _repo.Commit(message, signature, signature);
        }

        private void Change(string project)
        {
            File.AppendAllText(Path.Combine(_root, "src", project, project + ".cs"), "// fix\n");
            Commit("fix: " + project);
        }

        private void TagAll(string version)
        {
            foreach (var name in new[] { "liba", "libb", "app" })
            {
                _repo.ApplyTag($"{name}/v{version}");
            }
        }

        private void Checkout(string branch)
        {
            if (branch != "main")
            {
                Commands.Checkout(_repo, _repo.CreateBranch(branch));
            }
        }

        private (string Version, bool Changed) FromTask(string project)
        {
            MonoRepoVersionTask.ClearCache();
            var task = new MonoRepoVersionTask
            {
                BuildEngine = new MockBuildEngine(),
                ProjectPath = Path.Combine(_root, "src", project, project + ".csproj"),
                RepoRoot = _root,
                ConfigFile = Path.Combine(_root, "mr-version.yml"),
                IsPackable = true,
                EnableCache = false,
                Dependencies = project == "App"
                    ? new[] { new TaskItem(Path.Combine(_root, "src", "LibB", "LibB.csproj")) }
                    : Array.Empty<TaskItem>()
            };
            Assert.True(task.Execute());
            return (task.Version, task.VersionChanged);
        }

        private Dictionary<string, (string Version, bool Changed)> FromCli()
        {
            var startInfo = new ProcessStartInfo(CliParityTests.FindDotnet())
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = _root
            };
            foreach (var arg in new[] { CliParityTests.FindCli(), "report", "-r", _root, "-o", "json" })
            {
                startInfo.ArgumentList.Add(arg);
            }

            using var process = Process.Start(startInfo);
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            Assert.True(process.WaitForExit(120_000), "mr-version did not exit");
            Assert.True(process.ExitCode == 0, stderr.Result + stdout.Result);
            return JsonDocument.Parse(stdout.Result).RootElement.GetProperty("projects").EnumerateArray().ToDictionary(
                p => p.GetProperty("name").GetString(),
                p => (p.GetProperty("version").GetProperty("version").GetString(), p.GetProperty("version").GetProperty("versionChanged").GetBoolean()));
        }

        /// <summary>Checks the MSBuild task and, when it has been built, the CLI.</summary>
        private void AssertVersions(params (string Project, string Version, bool Changed)[] expected)
        {
            var fromCli = CliParityTests.FindCli() == null ? null : FromCli();
            foreach (var (project, version, changed) in expected)
            {
                Assert.Equal((project, version, changed), (project, FromTask(project).Version, FromTask(project).Changed));
                if (fromCli != null)
                {
                    Assert.Equal(("CLI " + project, version, changed), ("CLI " + project, fromCli[project].Version, fromCli[project].Changed));
                }
            }
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("release/9.0")]
        [InlineData("main")]
        [InlineData("dev")]
        [InlineData("feature/x")]
        public void UnchangedProjects_KeepTheirLastReleasedVersion(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);

            AssertVersions(("LibA", "8.5.3", false), ("LibB", "8.5.3", false), ("App", "8.5.3", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void FirstChange_GetsTheBaseVersion_AndOnlyForTheChangedProject(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Change("LibA");

            AssertVersions(("LibA", "9.0.0", true), ("LibB", "8.5.3", false), ("App", "8.5.3", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void PendingChange_SurvivesALaterTagOfAnotherProject(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Change("LibA");
            Change("LibB");
            _repo.ApplyTag("libb/v9.0.0");

            AssertVersions(("LibA", "9.0.0", true), ("LibB", "9.0.0", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void ChangeAfterTheBaseVersionIsTagged_GetsAPatchBump(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Change("LibA");
            _repo.ApplyTag("liba/v9.0.0");
            AssertVersions(("LibA", "9.0.0", false));

            Change("LibA");
            AssertVersions(("LibA", "9.0.1", true), ("LibB", "8.5.3", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void ChangeOnlyInADependency_IsAChange_EvenAfterTheDependencyIsTagged(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Change("LibB");
            AssertVersions(("LibB", "9.0.0", true), ("App", "9.0.0", true), ("LibA", "8.5.3", false));

            _repo.ApplyTag("libb/v9.0.0");
            AssertVersions(("LibB", "9.0.0", false), ("App", "9.0.0", true), ("LibA", "8.5.3", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void TagNotReachableFromHead_DoesNotHideAPendingChange(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Change("LibA");
            var working = _repo.Head.FriendlyName;

            Commands.Checkout(_repo, _repo.CreateBranch("side"));
            Change("LibB");
            _repo.ApplyTag("libb/v9.5.0");
            Commands.Checkout(_repo, _repo.Branches[working]);

            AssertVersions(("LibA", "9.0.0", true), ("LibB", "8.5.3", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void NewerGlobalRelease_CountsAsTheProjectsLastRelease(string branch)
        {
            TagAll("8.5.3");
            Change("LibA");
            _repo.ApplyTag("v8.6.0");
            Checkout(branch);
            AssertVersions(("LibA", "8.6.0", false), ("LibB", "8.6.0", false));

            Change("LibA");
            AssertVersions(("LibA", "9.0.0", true), ("LibB", "8.6.0", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void OnlyAGlobalTag_ProjectsKeepItUntilTheyOrADependencyChange(string branch)
        {
            _repo.ApplyTag("v8.5.3");
            Checkout(branch);
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "8.5.3", false), ("App", "8.5.3", false));

            Change("LibB");
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "9.0.0", true), ("App", "9.0.0", true));

            // Tagging another project does not hide App's pending change
            _repo.ApplyTag("libb/v9.0.0");
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "9.0.0", false), ("App", "9.0.0", true));

            _repo.ApplyTag("v9.0.0");
            Change("LibA");
            AssertVersions(("LibA", "9.0.1", true), ("App", "9.0.0", false));
        }

        [Theory]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void ProjectWithoutAnyTag_IsStillComparedWithTheNewestTag(string branch)
        {
            _repo.ApplyTag("libb/v8.5.3");
            Checkout(branch);
            AssertVersions(("LibA", "9.0.0", false));

            Change("LibA");
            AssertVersions(("LibA", "9.0.0", true));
        }

        [Theory]
        [InlineData("liba/v8.5.3;libb/v8.5.3;app/v8.5.3")]
        [InlineData("v8.5.3")]
        public void ReleaseBranchWithoutABaseVersion_ReleasesOnlyWhatChanged(string tags)
        {
            Write("mr-version.yml", "prereleaseType: none\ndefaultIncrement: patch\n");
            Commit("no base version");
            foreach (var tag in tags.Split(';')) _repo.ApplyTag(tag);
            Checkout("release/9.0");
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "8.5.3", false), ("App", "8.5.3", false));

            Change("LibB");
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "9.0.0", true), ("App", "9.0.0", true));

            _repo.ApplyTag("libb/v9.0.0");
            Change("LibB");
            AssertVersions(("LibA", "8.5.3", false), ("LibB", "9.0.1", true), ("App", "9.0.0", true));
        }

        private (bool Changed, string Against) HasChanges(string project)
        {
            var task = new HasChangesTask
            {
                BuildEngine = new MockBuildEngine(),
                ProjectPath = Path.Combine(_root, "src", project, project + ".csproj"),
                RepoRoot = _root,
                Dependencies = project == "App"
                    ? new[] { new TaskItem(Path.Combine(_root, "src", "LibB", "LibB.csproj")) }
                    : Array.Empty<TaskItem>()
            };
            Assert.True(task.Execute());
            return (task.HasChanges, task.ComparedAgainst);
        }

        [Theory]
        [InlineData("release/9.0")]
        [InlineData("v9.0.0")]
        [InlineData("main")]
        public void HasChangesTask_ComparesWithTheLastRelease(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Assert.Equal((false, "liba/v8.5.3"), HasChanges("LibA"));

            Change("LibB");
            Assert.Equal((false, "liba/v8.5.3"), HasChanges("LibA"));
            Assert.Equal((true, "libb/v8.5.3"), HasChanges("LibB"));
            Assert.Equal((true, "app/v8.5.3"), HasChanges("App"));

            _repo.ApplyTag("libb/v9.0.0");
            Assert.Equal((false, "libb/v9.0.0"), HasChanges("LibB"));
        }

        [Fact]
        public void HasChangesTask_OnAReleaseBranch_UsesANewerGlobalRelease()
        {
            TagAll("8.5.3");
            Change("LibA");
            _repo.ApplyTag("v8.6.0");
            Checkout("release/9.0");

            Assert.Equal((false, "v8.6.0"), HasChanges("LibA"));
        }

        [Theory]
        [InlineData("release/9.0")]
        [InlineData("main")]
        public void HasChangesTask_IgnoresTagsNotReachableFromHead(string branch)
        {
            TagAll("8.5.3");
            Checkout(branch);
            Commands.Checkout(_repo, _repo.CreateBranch("side"));
            Change("LibA");
            _repo.ApplyTag("liba/v9.0.0");
            Commands.Checkout(_repo, _repo.Branches[branch]);

            Assert.Equal((false, "liba/v8.5.3"), HasChanges("LibA"));
        }
    }
}
