using System;
using System.Collections.Generic;
using System.Linq;
using LibGit2Sharp;

namespace Mister.Version.Core.Services
{
    /// <summary>
    /// The history of one HEAD commit, kept in memory and shared by every version calculation in the process. A build
    /// versions each project with a new <see cref="GitService"/>; without sharing, each one walks the history again.
    /// A commit's ancestors never change, so a graph never becomes stale.
    /// </summary>
    internal sealed class CommitGraph
    {
        private const int MaxSharedGraphs = 4;

        // Folders deeper than this are not indexed; paths below them are compared directly
        private const int MaxIndexedDepth = 3;

        // The index costs one tree comparison per commit, which only pays off when more than one project uses it
        private const int DirectScopeQueries = 1;

        private static readonly Dictionary<string, CommitGraph> Shared = new Dictionary<string, CommitGraph>(StringComparer.Ordinal);

        private readonly object _lock = new object();
        private readonly ObjectId _head;

        private readonly Dictionary<ObjectId, int> _index = new Dictionary<ObjectId, int>();
        private readonly List<ObjectId> _ids = new List<ObjectId>();
        private readonly List<ObjectId[]> _parentIds = new List<ObjectId[]>();
        private bool _complete;

        // The walk in progress; it belongs to the repository instance that started it
        private Repository _walkOwner;
        private IEnumerator<Commit> _walk;

        private int[][] _parents;
        private int[] _order;
        private int _heightQueries;
        private int _scopeQueries;

        private readonly Dictionary<string, Dictionary<int, bool>> _confirmed = new Dictionary<string, Dictionary<int, bool>>(StringComparer.Ordinal);
        private bool[] _pathsIndexed;
        private readonly Dictionary<string, Changes> _changedPaths = new Dictionary<string, Changes>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Changes> _changedLeaves = new Dictionary<string, Changes>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The commits that changed a path, and whether it was always spelled the same.</summary>
        private sealed class Changes
        {
            internal string Path;
            internal bool MixedCase;
            internal readonly List<int> Commits = new List<int>();

            /// <summary>For each commit, the folder before and after it (null: not there); only where indexing stopped.</summary>
            internal List<(ObjectId Before, ObjectId After)?> Folders;
        }

        internal CommitGraph(ObjectId head)
        {
            _head = head;
        }

        /// <summary>The number of history walks started in this process (for tests).</summary>
        internal static int WalksStarted;

        /// <summary>
        /// The shared graph of <paramref name="head"/>. A shallow clone gets a private one, because fetching more
        /// history changes what is reachable from the same commit.
        /// </summary>
        internal static CommitGraph For(Repository repository, Commit head)
        {
            if (repository.Info.IsShallow)
                return new CommitGraph(head.Id);

            var key = repository.Info.Path + "|" + head.Sha;
            lock (Shared)
            {
                if (!Shared.TryGetValue(key, out var graph))
                {
                    if (Shared.Count >= MaxSharedGraphs)
                        Shared.Clear();
                    Shared[key] = graph = new CommitGraph(head.Id);
                }
                return graph;
            }
        }

        internal static void ClearShared()
        {
            lock (Shared)
            {
                Shared.Clear();
            }
        }

        /// <summary>
        /// Whether a commit is HEAD or one of its ancestors. The first repository instance walks only as far as
        /// needed; when a second one needs more, the whole history is read once for all of them.
        /// </summary>
        internal bool Contains(Repository repository, ObjectId commit)
        {
            lock (_lock)
            {
                if (_index.ContainsKey(commit))
                    return true;
                if (_complete)
                    return false;

                if (_walk == null && _ids.Count == 0)
                {
                    StartWalk(repository);
                }
                else if (!ReferenceEquals(_walkOwner, repository))
                {
                    Complete(repository);
                    return _index.ContainsKey(commit);
                }

                while (Advance())
                {
                    if (_ids[_ids.Count - 1] == commit)
                        return true;
                }
                return false;
            }
        }

        /// <summary>
        /// Counts the commits reachable from HEAD but not from <paramref name="from"/> (null: all commits). Null when the
        /// caller should ask git: for a single project that is cheaper than reading the whole history.
        /// </summary>
        internal int? CountSince(Repository repository, ObjectId from)
        {
            lock (_lock)
            {
                if (!_complete && _heightQueries++ == 0)
                    return null;
                Complete(repository);
                var excluded = AncestorsOf(from);
                return excluded == null ? (int?)null : excluded.Count(e => !e);
            }
        }

        /// <summary>
        /// The commits reachable from HEAD but not from <paramref name="from"/> (null: all commits) that changed one of the
        /// paths (null: any path) relative to their first parent, newest first. Null when the caller should ask git.
        /// </summary>
        internal List<ObjectId> CommitsSince(Repository repository, ObjectId from, IReadOnlyCollection<string> paths)
        {
            lock (_lock)
            {
                if (_scopeQueries++ < DirectScopeQueries)
                    return null;
                Complete(repository);
                var excluded = AncestorsOf(from);
                if (excluded == null)
                    return null;
                EnsureOrder(repository);

                IEnumerable<int> selected;
                if (paths == null)
                {
                    selected = Enumerable.Range(0, _ids.Count).Where(i => !excluded[i]);
                }
                else
                {
                    IndexPaths(repository, excluded);
                    selected = paths.SelectMany(path => CommitsChanging(repository, path, excluded)).Distinct();
                }
                return selected.OrderBy(i => _order[i]).Select(i => _ids[i]).ToList();
            }
        }

        /// <summary>
        /// Whether a merge brings in (from its other parents) one of <paramref name="commits"/>. Null when unknown.
        /// </summary>
        internal bool? MergeBringsInAnyOf(ObjectId merge, ICollection<ObjectId> commits)
        {
            lock (_lock)
            {
                if (!_complete || !_index.TryGetValue(merge, out var index))
                    return null;
                var parents = Parents()[index];
                if (parents.Length == 0)
                    return false;
                var mainline = Reach(parents.Take(1));
                var brought = Reach(parents.Skip(1));
                return commits.Any(c => _index.TryGetValue(c, out var i) && brought[i] && !mainline[i]);
            }
        }

        /// <summary>Stops a walk that belongs to a repository instance about to be disposed.</summary>
        internal void Release(Repository repository)
        {
            lock (_lock)
            {
                if (ReferenceEquals(_walkOwner, repository))
                    StopWalk();
            }
        }

        private void StartWalk(Repository repository)
        {
            System.Threading.Interlocked.Increment(ref WalksStarted);
            _walkOwner = repository;
            _walk = repository.Commits.QueryBy(new CommitFilter
            {
                IncludeReachableFrom = _head,
                SortBy = CommitSortStrategies.None
            }).GetEnumerator();
        }

        private void StopWalk()
        {
            _walk?.Dispose();
            _walk = null;
            _walkOwner = null;
        }

        private bool Advance()
        {
            try
            {
                if (!_walk.MoveNext())
                {
                    _complete = true;
                    StopWalk();
                    return false;
                }
                var commit = _walk.Current;
                var parents = commit.Parents.Select(p => p.Id).ToArray();
                _index[commit.Id] = _ids.Count;
                _ids.Add(commit.Id);
                _parentIds.Add(parents);
                return true;
            }
            catch
            {
                StopWalk(); // the next query starts over
                throw;
            }
        }

        private void Complete(Repository repository)
        {
            if (_complete)
                return;
            if (_walk == null || !ReferenceEquals(_walkOwner, repository))
            {
                StopWalk();
                _index.Clear();
                _ids.Clear();
                _parentIds.Clear();
                StartWalk(repository);
            }
            while (Advance())
            {
            }
        }

        /// <summary>Parent links as indexes. Parents outside the graph (the boundary of a shallow clone) are left out.</summary>
        private int[][] Parents()
        {
            return _parents ?? (_parents = _parentIds
                .Select(ids => ids.Where(_index.ContainsKey).Select(id => _index[id]).ToArray())
                .ToArray());
        }

        private bool[] Reach(IEnumerable<int> starts)
        {
            var parents = Parents();
            var reached = new bool[parents.Length];
            var pending = new Stack<int>();
            foreach (var start in starts)
            {
                reached[start] = true;
                pending.Push(start);
            }
            while (pending.Count > 0)
            {
                foreach (var parent in parents[pending.Pop()])
                {
                    if (!reached[parent])
                    {
                        reached[parent] = true;
                        pending.Push(parent);
                    }
                }
            }
            return reached;
        }

        /// <summary>A commit and its ancestors; null when the commit is not part of this history.</summary>
        private bool[] AncestorsOf(ObjectId commit)
        {
            if (commit == null)
                return new bool[_ids.Count];
            return _index.TryGetValue(commit, out var index) ? Reach(new[] { index }) : null;
        }

        private void EnsureOrder(Repository repository)
        {
            if (_order != null)
                return;
            var order = new int[_ids.Count];
            var position = 0;
            foreach (var commit in repository.Commits.QueryBy(new CommitFilter
            {
                IncludeReachableFrom = _head,
                SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time
            }))
            {
                order[_index[commit.Id]] = position++;
            }
            _order = order;
        }

        /// <summary>The commits that changed a path, including changes to a file or submodule above it.</summary>
        private IEnumerable<int> CommitsChanging(Repository repository, string path, bool[] excluded)
        {
            if (_changedPaths.TryGetValue(path, out var changes))
            {
                // A path that was only ever spelled this way changed in exactly these commits. With other spellings (a
                // folder renamed from "Lib" to "lib") the trees decide.
                var exact = !changes.MixedCase && string.Equals(changes.Path, path, StringComparison.Ordinal);
                foreach (var i in changes.Commits)
                {
                    if (!excluded[i] && (exact || Confirm(repository, path, i)))
                        yield return i;
                }
            }

            // A path below a file, a submodule or the indexed depth has no entry of its own
            for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
            {
                var folder = path.Substring(0, slash);
                if (!_changedLeaves.TryGetValue(folder, out var above))
                    continue;
                var exact = !above.MixedCase && string.Equals(above.Path, folder, StringComparison.Ordinal);
                for (var n = 0; n < above.Commits.Count; n++)
                {
                    var i = above.Commits[n];
                    if (!excluded[i] && Confirm(repository, path, i, exact ? above.Folders[n] : null, slash + 1))
                        yield return i;
                }
            }
        }

        /// <summary>
        /// Whether a commit changed a path, by its trees: from a folder above the path when that is known, otherwise from
        /// the root. Kept, because projects share dependencies.
        /// </summary>
        private bool Confirm(Repository repository, string path, int i, (ObjectId Before, ObjectId After)? folder = null, int below = 0)
        {
            if (!_confirmed.TryGetValue(path, out var known))
                _confirmed[path] = known = new Dictionary<int, bool>();
            if (known.TryGetValue(i, out var changed))
                return changed;

            if (folder != null)
            {
                var (before, after) = folder.Value;
                changed = GitService.PathChanged(
                    before == null ? null : repository.Lookup<Tree>(before),
                    after == null ? null : repository.Lookup<Tree>(after),
                    path.Substring(below));
            }
            else
            {
                var parent = _parentIds[i].Length == 0 ? null : repository.Lookup<Commit>(_parentIds[i][0]);
                changed = GitService.PathChanged(parent?.Tree, repository.Lookup<Commit>(_ids[i]).Tree, path);
            }
            return known[i] = changed;
        }

        /// <summary>Records which paths each commit changed relative to its first parent, for commits not seen yet.</summary>
        private void IndexPaths(Repository repository, bool[] excluded)
        {
            if (_pathsIndexed == null)
                _pathsIndexed = new bool[_ids.Count];

            var trees = new TreeReader(repository);
            for (var i = 0; i < _ids.Count; i++)
            {
                if (excluded[i] || _pathsIndexed[i])
                    continue;
                var parent = _parentIds[i].Length == 0 ? null : repository.Lookup<Commit>(_parentIds[i][0]);
                CompareTrees(trees, parent?.Tree.Id, repository.Lookup<Commit>(_ids[i]).Tree.Id, string.Empty, 1, i);
                _pathsIndexed[i] = true;
            }
        }

        private void CompareTrees(TreeReader trees, ObjectId before, ObjectId after, string prefix, int depth, int commit)
        {
            if (before == after)
                return;
            var old = trees.Read(before);
            var current = trees.Read(after);
            foreach (var pair in current)
            {
                old.TryGetValue(pair.Key, out var previous);
                if (previous == null || previous.Id != pair.Value.Id || previous.Mode != pair.Value.Mode)
                    Record(trees, previous, pair.Value, prefix + pair.Key, depth, commit);
            }
            foreach (var pair in old)
            {
                if (!current.ContainsKey(pair.Key))
                    Record(trees, pair.Value, null, prefix + pair.Key, depth, commit);
            }
        }

        private void Record(TreeReader trees, TreeReader.Entry before, TreeReader.Entry after, string path, int depth, int commit)
        {
            Add(_changedPaths, path, commit);
            var bothFoldersOrMissing = (before == null || before.IsTree) && (after == null || after.IsTree);
            if (!bothFoldersOrMissing || depth >= MaxIndexedDepth)
            {
                var leaf = Add(_changedLeaves, path, commit);
                leaf.Folders = leaf.Folders ?? new List<(ObjectId Before, ObjectId After)?>();
                leaf.Folders.Add(bothFoldersOrMissing ? (before?.Id, after?.Id) : ((ObjectId, ObjectId)?)null);
                return;
            }
            CompareTrees(trees, before?.Id, after?.Id, path + "/", depth + 1, commit);
        }

        private static Changes Add(Dictionary<string, Changes> map, string path, int commit)
        {
            if (!map.TryGetValue(path, out var changes))
                map[path] = changes = new Changes { Path = path };
            else if (!changes.MixedCase && !string.Equals(changes.Path, path, StringComparison.Ordinal))
                changes.MixedCase = true;
            changes.Commits.Add(commit);
            return changes;
        }

        /// <summary>Reads tree objects, keeping recent ones: a commit's tree is also its child's "before" tree.</summary>
        private sealed class TreeReader
        {
            private const int MaxTrees = 512;
            private static readonly Dictionary<string, Entry> Empty = new Dictionary<string, Entry>();

            private readonly Repository _repository;

            // Two generations: trees that are still used survive when the older generation is dropped
            private Dictionary<ObjectId, Dictionary<string, Entry>> _trees = new Dictionary<ObjectId, Dictionary<string, Entry>>();
            private Dictionary<ObjectId, Dictionary<string, Entry>> _olderTrees = new Dictionary<ObjectId, Dictionary<string, Entry>>();

            internal TreeReader(Repository repository)
            {
                _repository = repository;
            }

            internal sealed class Entry
            {
                internal ObjectId Id;
                internal Mode Mode;
                internal bool IsTree;
            }

            internal Dictionary<string, Entry> Read(ObjectId id)
            {
                if (id == null)
                    return Empty;
                if (_trees.TryGetValue(id, out var entries))
                    return entries;
                if (!_olderTrees.TryGetValue(id, out entries))
                {
                    entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
                    foreach (var entry in _repository.Lookup<Tree>(id))
                    {
                        entries[entry.Name] = new Entry
                        {
                            Id = entry.Target.Id,
                            Mode = entry.Mode,
                            IsTree = entry.TargetType == TreeEntryTargetType.Tree
                        };
                    }
                }
                if (_trees.Count >= MaxTrees)
                {
                    _olderTrees = _trees;
                    _trees = new Dictionary<ObjectId, Dictionary<string, Entry>>();
                }
                return _trees[id] = entries;
            }
        }
    }
}
