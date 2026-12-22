using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibGit2Sharp;
using Mister.Version.Core.Models;
using Mister.Version.Core.Services;
using Xunit;

namespace Mister.Version.Tests
{
    /// <summary>
    /// The history, tag list and folder comparisons shared by all projects of a build give the same answers as git.
    /// </summary>
    [Collection("VersionResultCache")]
    public class SharedHistoryTests : IDisposable
    {
        private readonly string _root;
        private readonly Repository _repo;
        private int _minutes;

        public SharedHistoryTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "mrv-history-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            Repository.Init(_root);
            _repo = new Repository(_root);
            _repo.Refs.UpdateTarget("HEAD", "refs/heads/main");
            CommitGraph.ClearShared();
        }

        public void Dispose()
        {
            CommitGraph.ClearShared();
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

        private Signature Author() => new Signature("T", "t@example.invalid", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMinutes(_minutes++));

        private void Write(string path, string content)
        {
            var full = Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content);
        }

        private Commit Commit(string message)
        {
            Commands.Stage(_repo, "*");
            return _repo.Commit(message, Author(), Author(), new CommitOptions { AllowEmptyCommit = true });
        }

        private static readonly string[] Files =
        {
            "root.txt", "src/a/a.cs", "src/a/deep/er/a.cs", "src/a/deep/other/a.cs", "src/ab/b.cs", "lib/one/x.cs", "lib/two/y.cs", "lib/z.cs"
        };

        private static readonly string[] Scopes =
        {
            "src/a", "src/ab", "src", "src/a/deep/er", "src/a/deep/other", "lib/one", "lib/z.cs", "LIB/TWO", "missing/dir"
        };

        /// <summary>A history with side branches, merges, renames and deletes.</summary>
        private void CreateHistory(int seed)
        {
            var random = new Random(seed);
            foreach (var file in Files) Write(file, "0");
            Commit("init");
            for (var i = 0; i < 25; i++)
            {
                var side = i % 4 == 1;
                var main = _repo.Head.FriendlyName;
                if (side)
                {
                    Commands.Checkout(_repo, _repo.CreateBranch("side" + i));
                }
                for (var c = random.Next(1, 4); c > 0; c--)
                {
                    var file = Files[random.Next(Files.Length)];
                    var full = Path.Combine(_root, file.Replace('/', Path.DirectorySeparatorChar));
                    if (random.Next(5) == 0 && File.Exists(full))
                        File.Delete(full);
                    else if (random.Next(6) == 0 && File.Exists(full))
                        File.Move(full, full + "." + i + c);
                    else
                        Write(file, i + "." + c);
                    Commit("fix: " + i + "." + c);
                }
                if (side)
                {
                    Commands.Checkout(_repo, _repo.Branches[main]);
                    Write("root-" + i + ".txt", "main");
                    Commit("chore: main " + i);
                    _repo.Merge(_repo.Branches["side" + i], Author(), new MergeOptions { FastForwardStrategy = FastForwardStrategy.NoFastForward });
                }
            }
        }

        private List<Commit> FromGit(Commit from) => _repo.Commits.QueryBy(new CommitFilter
        {
            IncludeReachableFrom = _repo.Head.Tip,
            ExcludeReachableFrom = from,
            SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time
        }).ToList();

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void SharedHistory_AnswersLikeGit(int seed)
        {
            CreateHistory(seed);
            var graph = CommitGraph.For(_repo, _repo.Head.Tip);
            var all = FromGit(null);
            Assert.True(all.Count(c => c.Parents.Count() > 1) >= 3, "the history should contain merges");

            // The first request of each kind is left to git
            Assert.Null(graph.CountSince(_repo, null));
            Assert.Null(graph.CommitsSince(_repo, null, null));

            foreach (var from in all.Where((_, i) => i % 5 == 0).Append(null))
            {
                var expected = FromGit(from);
                Assert.Equal(expected.Count, graph.CountSince(_repo, from?.Id));
                Assert.Equal(expected.Select(c => c.Id), graph.CommitsSince(_repo, from?.Id, null));

                foreach (var scope in Scopes)
                {
                    var changing = expected.Where(c => GitService.PathChanged(c.Parents.FirstOrDefault()?.Tree, c.Tree, scope)).Select(c => c.Id);
                    Assert.Equal(changing, graph.CommitsSince(_repo, from?.Id, new[] { scope }));
                }
                var either = expected.Where(c => new[] { "src/a", "lib/one" }.Any(s => GitService.PathChanged(c.Parents.FirstOrDefault()?.Tree, c.Tree, s)));
                Assert.Equal(either.Select(c => c.Id), graph.CommitsSince(_repo, from?.Id, new[] { "src/a", "lib/one" }));
            }

            foreach (var merge in all.Where(c => c.Parents.Count() > 1))
            {
                var brought = _repo.Commits.QueryBy(new CommitFilter
                {
                    IncludeReachableFrom = merge.Parents.Skip(1).ToList(),
                    ExcludeReachableFrom = merge.Parents.First()
                }).Select(c => c.Id).ToHashSet();
                foreach (var commit in all)
                    Assert.Equal(brought.Contains(commit.Id), graph.MergeBringsInAnyOf(merge.Id, new[] { commit.Id }));
            }
        }

        [Fact]
        public void SharedHistory_FolderThatChangedItsCase_AnswersLikeTheTrees()
        {
            // Written as trees, because a case-insensitive file system can't hold both spellings
            Commit AddCommit(string folder, string content, Commit parent)
            {
                var blob = _repo.ObjectDatabase.CreateBlob(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content)));
                var tree = _repo.ObjectDatabase.CreateTree(new TreeDefinition().Add(folder + "/deep/a/b/c/d.cs", blob, Mode.NonExecutableFile));
                return _repo.ObjectDatabase.CreateCommit(Author(), Author(), content, tree, parent == null ? new Commit[0] : new[] { parent }, false);
            }
            var tip = AddCommit("Lib", "1", null);
            tip = AddCommit("lib", "1", tip);
            tip = AddCommit("lib", "2", tip);
            _repo.Refs.Add("refs/heads/main", tip.Id, true);

            var graph = CommitGraph.For(_repo, tip);
            graph.CommitsSince(_repo, null, null);
            foreach (var scope in new[] { "lib", "Lib", "LIB/deep", "lib/deep/a/b/c", "lib/deep/a/b/c/d.cs", "lib/deep/a/b/c/e" })
            {
                var expected = FromGit(null).Where(c => GitService.PathChanged(c.Parents.FirstOrDefault()?.Tree, c.Tree, scope)).Select(c => c.Id);
                Assert.Equal(expected, graph.CommitsSince(_repo, null, new[] { scope }));
            }
        }

        [Theory]
        [InlineData(4)]
        [InlineData(5)]
        public void ChangedFiles_AreThoseOfGitsDiff(int seed)
        {
            CreateHistory(seed);
            var head = _repo.Head.Tip;
            foreach (var from in FromGit(null))
            {
                var diff = _repo.Diff.Compare<TreeChanges>(from.Tree, head.Tree, new CompareOptions { Similarity = SimilarityOptions.None })
                    .Select(c => c.Path).ToList();
                foreach (var scope in new[] { "", "src/a", "src", "lib/one", "lib/z.cs", "missing" })
                {
                    var files = new List<string>();
                    GitService.AddChangedFiles(from.Tree, head.Tree, scope, files);
                    Assert.Equal(
                        diff.Where(p => scope == "" || GitService.IsUnderDirectory(p, scope)).OrderBy(p => p, StringComparer.Ordinal),
                        files.OrderBy(p => p, StringComparer.Ordinal));
                }
            }
        }

        [Fact]
        public void ChangedFiles_FileReplacedByFolder_ReportsBoth()
        {
            Write("src/thing", "file");
            var before = Commit("file");
            File.Delete(Path.Combine(_root, "src", "thing"));
            Write("src/thing/inner.cs", "folder");
            var after = Commit("folder");

            var files = new List<string>();
            GitService.AddChangedFiles(before.Tree, after.Tree, "src", files);

            Assert.Equal(new[] { "src/thing", "src/thing/inner.cs" }, files.OrderBy(f => f, StringComparer.Ordinal));
        }

        [Fact]
        public void Reachability_ManyInstances_WalkTheHistoryAtMostTwice()
        {
            CreateHistory(6);
            var reachable = FromGit(null);
            var elsewhere = _repo.ObjectDatabase.CreateCommit(Author(), Author(), "elsewhere", _repo.Head.Tip.Tree, new[] { _repo.Head.Tip }, false);
            var before = CommitGraph.WalksStarted;

            for (var project = 0; project < 10; project++)
            {
                using var git = new GitService(_root);
                Assert.True(git.IsCommitReachable(git.Repository.Lookup<Commit>(reachable[project].Id)));
                Assert.True(git.IsCommitReachable(git.Repository.Lookup<Commit>(reachable[reachable.Count - 1 - project].Id)));
                Assert.False(git.IsCommitReachable(git.Repository.Lookup<Commit>(elsewhere.Id)));
            }

            // One for the first project, and at most one more when a later project needs the rest
            Assert.InRange(CommitGraph.WalksStarted - before, 1, 2);
        }

        [Fact]
        public void Reachability_InstanceDisposedDuringItsWalk_OthersStillAnswer()
        {
            CreateHistory(7);
            var ids = FromGit(null).Select(c => c.Id).ToList();
            using (var first = new GitService(_root))
                Assert.True(first.IsCommitReachable(first.Repository.Lookup<Commit>(ids[1])));

            using var second = new GitService(_root);
            Assert.True(second.IsCommitReachable(second.Repository.Lookup<Commit>(ids[ids.Count - 1])));
        }

        [Fact]
        public void TagIndex_FindsWhatAScanOfAllTagsFinds()
        {
            Commit("init");
            foreach (var name in new[] { "v1.0.0", "V2.0.0", "app-v1.0.0", "App-v1.0.1", "App/v1.1.0", "app/v1.2.0", "app-v", "app.core-v3.0.0", "app-extra-v4.0.0", "zeta/v1.0.0" })
                _repo.ApplyTag(name);

            var prefixes = new[] { "app-v", "App/v", "v" };
            var expected = _repo.Refs.FromGlob("refs/tags/*").Select(r => r.CanonicalName.Substring("refs/tags/".Length))
                .Select(n => (Name: n, Prefix: prefixes.FirstOrDefault(p => n.Length > p.Length && n.StartsWith(p, StringComparison.OrdinalIgnoreCase))))
                .Where(t => t.Prefix != null)
                .Select(t => t.Name + "=" + t.Name.Substring(t.Prefix.Length));

            Assert.Equal(expected, TagIndex.Read(_repo).Find(prefixes).Select(t => t.Tag.Name + "=" + t.Version));
        }

        [Fact]
        public void CachedTag_FromADisposedInstance_CanStillBeCompared()
        {
            Write("src/App/App.cs", "1");
            Commit("init");
            _repo.ApplyTag("App-v1.0.0");
            var cache = new VersionCache(_root, "state");
            var options = new VersionOptions { TagPrefix = "v", ProjectName = "App" };

            using (var first = new GitService(_root, cache))
                first.GetProjectVersionTag("App", BranchType.Main, "v", options).SemVer.Patch = 99;

            using var second = new GitService(_root, cache);
            var tag = second.GetProjectVersionTag("App", BranchType.Main, "v", options);

            Assert.NotNull(tag.Commit.Tree["src/App/App.cs"]);
            Assert.False(second.ProjectHasChangedSinceTag(tag.Commit, "src/App", new List<string>(), _root));
        }

        [Fact]
        public void GlobalTags_AreNotSharedAsMutableObjects_AndNewTagsAreSeen()
        {
            Commit("init");
            _repo.ApplyTag("v1.0.0");
            var cache = new VersionCache(_root, "state");
            var options = new VersionOptions { TagPrefix = "v" };

            using var first = new GitService(_root, cache);
            first.GetGlobalVersionTag(BranchType.Main, options).SemVer.Major = 50;
            using var second = new GitService(_root, cache);
            Assert.Equal("1.0.0", second.GetGlobalVersionTag(BranchType.Main, options).SemVer.ToString());

            Assert.True(second.CreateTag("v2.0.0", "release", true));

            Assert.Equal("2.0.0", second.GetGlobalVersionTag(BranchType.Main, options).SemVer.ToString());
            using var third = new GitService(_root, cache);
            Assert.Equal("2.0.0", third.GetGlobalVersionTag(BranchType.Main, options).SemVer.ToString());
        }

        [Theory]
        [InlineData("v1.0.0", true)]
        [InlineData("app/v1.0.0", true)]
        [InlineData("app", false)]
        [InlineData("v1", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        [InlineData("not a..valid~name", false)]
        public void TagExists_LooksUpTheExactName(string name, bool expected)
        {
            Commit("init");
            _repo.ApplyTag("v1.0.0");
            _repo.ApplyTag("app/v1.0.0");
            using var git = new GitService(_root);
            Assert.Equal(expected, git.TagExists(name));
        }
    }
}
