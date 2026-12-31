#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ModConfigEnhance;

internal static class ConfigLinkageLayout
{
    internal sealed class Item
    {
        internal readonly string Guid;
        internal readonly LinkageEntry? Entry;
        internal readonly LinkageEntry? Parent;
        internal readonly LinkageMetadata Meta;
        internal readonly int Index;
        internal readonly bool FlatRootGroup;

        internal Item(int index, string guid, LinkageEntry? entry, LinkageEntry? parent, LinkageMetadata meta,
            bool flatRootGroup = false)
        {
            FlatRootGroup = flatRootGroup;
            Index = index;
            Guid = guid;
            Entry = entry;
            Parent = parent;
            Meta = meta;
        }
    }

    internal sealed class Block
    {
        internal readonly Item First;
        internal readonly Block? Outer;
        internal readonly string? Name;
        internal readonly bool Advanced;
        internal readonly bool Collapsible;
        internal readonly int Depth;
        internal readonly string Path;

        internal Block(Item first, Block? outer, string? name, bool advanced, bool collapsible, int depth, string path)
        {
            First = first;
            Outer = outer;
            Name = name;
            Advanced = advanced;
            Collapsible = collapsible;
            Depth = Math.Min(2, depth);
            Path = path;
        }

        internal bool IsRoot => !Advanced && Depth == 0;
        internal float Gap => IsRoot ? 12f : 0f;
        internal float Height => Gap + (Advanced ? 30f : IsRoot ? 38f : 32f);
        internal float FontSize => Advanced ? 15f : IsRoot ? 20f : 17f;
        internal (Block?,string,string?,string?) AdvancedScope =>
            (Outer,First.Guid,First.Entry?.DisplaySection,Name ?? Outer?.Name);

        internal static float AdvancedWidth(string caption, float measured, float available)
        {
            if (float.IsNaN(measured) || float.IsInfinity(measured) || measured <= 0)
                measured = caption.Sum(character => character >= 0x2e80 ? 15f : 9f);
            float width = Math.Max(80f, (float)Math.Ceiling(measured) + 46f);
            return available > 0 ? Math.Min(width, available) : width;
        }

        internal bool ContainsGroup(Item item)
        {
            if (First.Guid != item.Guid || First.Entry?.DisplaySection != item.Entry?.DisplaySection) return false;
            if (Name != null) return Name == item.Meta.Group;
            return Advanced && Outer?.ContainsGroup(item) == true;
        }
    }

    internal static void Arrange(IReadOnlyList<Item> items, Action<Block> header, Action<Item, Block?, int> cell)
    {
        var visible = items.Where(item => item.Entry != null).Select(item => item.Entry!).ToHashSet();
        var children = items.ToLookup(item => item.Parent != null && visible.Contains(item.Parent) &&
            item.Parent.DisplaySection == item.Entry?.DisplaySection ? item.Parent : null);
        var visited = new HashSet<int>();
        void Visit(LinkageEntry? parent, Block? outer, int depth)
        {
            var siblings = children[parent].OrderBy(item => item.Meta.Order == null).ThenBy(item => item.Meta.Order);
            var groups = siblings.GroupBy(item => item.Entry == null || item.Meta.Group == null && !item.Meta.Advanced
                ? (Guid: "", Section: "", Name: (string?)null, Single: item.Index)
                : (item.Guid, Section: item.Entry!.DisplaySection, Name: item.Meta.Group, Single: -1));
            foreach (var group in groups)
            {
                var block = outer;
                int level = depth;
                string path = Uri.EscapeDataString(group.First().Meta.Parent ?? "");
                if (group.Key.Name != null && outer?.ContainsGroup(group.First()) != true && group.Any(item => !item.Meta.Advanced))
                {
                    block = new Block(group.First(item => !item.Meta.Advanced), outer, group.Key.Name, false,
                        group.Any(item => item.Meta.Collapsible), level, path);
                    // A manager's top-level headings organize the page without shrinking primary controls.
                    if (depth != 0 || !group.First().FlatRootGroup) level++;
                    header(block);
                }
                foreach (var part in group.GroupBy(item => item.Meta.Advanced).OrderBy(part => part.Key))
                {
                    var current = block;
                    int indent = level;
                    if (part.Key)
                    {
                        current = new Block(part.First(), block, group.Key.Name, true, true, indent++, path);
                        header(current);
                    }
                    foreach (var item in part)
                    {
                        if (!visited.Add(item.Index)) continue;
                        cell(item, current, Math.Min(2, indent));
                        if (item.Entry == null || !children.Contains(item.Entry)) continue;
                        Visit(item.Entry, current, indent + 1);
                    }
                }
            }
        }
        Visit(null, null, 0);
    }
}
