using System;
using System.Collections.Generic;
using LibGit2Sharp;

namespace Mister.Version.Core.Services
{
    /// <summary>
    /// The repository's tags as (name, target sha), read once and sorted by name, so a project finds its own tags
    /// without looking at every tag in the repository.
    /// </summary>
    internal sealed class TagIndex
    {
        internal sealed class Entry
        {
            internal string Name;
            internal string TargetSha;
            /// <summary>Position in git's own order, which decides between tags of the same version.</summary>
            internal int Position;
        }

        private readonly List<Entry> _byName;
        private readonly Dictionary<string, object> _globalCandidates = new Dictionary<string, object>(StringComparer.Ordinal);

        private TagIndex(List<Entry> entries)
        {
            _byName = entries;
            _byName.Sort((a, b) =>
            {
                var order = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                return order != 0 ? order : a.Position.CompareTo(b.Position);
            });
        }

        /// <summary>
        /// Sha of the most recently authored tagged commit: null until it is looked up, "" when no tag points at a commit.
        /// </summary>
        internal string NewestTaggedCommitSha { get; set; }

        internal static TagIndex Read(Repository repository)
        {
            var entries = new List<Entry>();
            foreach (var reference in repository.Refs.FromGlob("refs/tags/*"))
            {
                var direct = reference.ResolveToDirectReference();
                if (direct?.TargetIdentifier == null)
                    continue;
                entries.Add(new Entry
                {
                    Name = reference.CanonicalName.Substring("refs/tags/".Length),
                    TargetSha = direct.TargetIdentifier,
                    Position = entries.Count
                });
            }
            return new TagIndex(entries);
        }

        /// <summary>
        /// Tags that start with one of the prefixes (ignoring case) and have text after it, in git's order, with the
        /// text after the first prefix that matches.
        /// </summary>
        internal List<(Entry Tag, string Version)> Find(IEnumerable<string> prefixes)
        {
            var found = new List<(Entry Tag, string Version)>();
            var seen = new HashSet<Entry>();
            foreach (var prefix in prefixes)
            {
                for (var i = FirstAtOrAfter(prefix); i < _byName.Count; i++)
                {
                    var tag = _byName[i];
                    if (!tag.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        break;
                    if (tag.Name.Length > prefix.Length && seen.Add(tag))
                        found.Add((tag, tag.Name.Substring(prefix.Length)));
                }
            }
            found.Sort((a, b) => a.Tag.Position.CompareTo(b.Tag.Position));
            return found;
        }

        /// <summary>The global version tags for a prefix, parsed and ordered once for every project.</summary>
        internal List<T> GlobalCandidates<T>(string prefix, Func<List<T>> create)
        {
            lock (_globalCandidates)
            {
                if (!_globalCandidates.TryGetValue(prefix, out var candidates))
                    _globalCandidates[prefix] = candidates = create();
                return (List<T>)candidates;
            }
        }

        private int FirstAtOrAfter(string prefix)
        {
            int low = 0, high = _byName.Count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (StringComparer.OrdinalIgnoreCase.Compare(_byName[middle].Name, prefix) < 0)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }
}
