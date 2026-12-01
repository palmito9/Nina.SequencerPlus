using FluentAssertions;
using FluentAssertions.Execution;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // PR #2's template test, extended as its review asks (E2, item 9): every binding path in Sequencer+'s XAML names a
    // property of the type its data context has. The test reads the XAML and follows the data context as WPF does: a
    // template's DataType, NINA's "<type>_Mini" and "<plugin name>_Options" keys, DataContext="{Binding ...}", an
    // ItemsControl's item type for its ItemTemplate and ItemContainerStyle, Content and Header for their templates,
    // "DataContext.X" through a RelativeSource ancestor, and an ancestor's own properties for the file's own class. A
    // path that names no property of a class fails (the Options page bound v3's Globals.Items and LogMode, to-do 10); a
    // binding whose context the XAML does not type (another plugin's type, an interface, an untyped list, the data
    // context of a UserControl) is listed in the test output.
    [TestFixture]
    public class TemplateBindingPathTests {

        private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static readonly string RepositoryRoot = FindRepositoryRoot();

        private static readonly string PluginName =
            typeof(SequencerPlusPlugin).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title;

        private const string PanelSymbolLists = "the Sequencer+ Panel's symbol lists: v3's expression class provided them, "
            + "NINA's Expression has none; Carl, 30 Nov: restore them in a row of their own";

        private const string TriggerBarButtons = "the shared button bar's Reset and Clone on a trigger: NINA's triggers have "
            + "no such commands, the same in v3; Carl, 30 Nov: a row of their own";

        private static readonly string Panel = Path.Combine("SequencerPlus", "Dockable", "DockableTemplates.xaml");
        private static readonly string Instructions = Path.Combine("SequencerPlus", "Views", "WhenTemplates.xaml");

        // Dead bindings that stay until a row of their own fixes them, by file, data-context type and path, each with its
        // reason. A listed binding that is no longer dead fails the test, so the list follows.
        private static readonly IReadOnlyDictionary<(string File, string Context, string Path), string> KnownDead =
            new Dictionary<(string, string, string), string> {
                [(Panel, "SequencerPlusPluginDockable", "Exp.GenericData")] = PanelSymbolLists,
                [(Panel, "SequencerPlusPluginDockable", "Exp.GaugeSwitchData")] = PanelSymbolLists,
                [(Panel, "SequencerPlusPluginDockable", "Exp.WeatherData")] = PanelSymbolLists,
                [(Instructions, "WhenSwitch", "ResetProgressCommand")] = TriggerBarButtons,
                [(Instructions, "WhenSwitch", "AddCloneToParentCommand")] = TriggerBarButtons,
                [(Instructions, "WhenUnsafe", "ResetProgressCommand")] = TriggerBarButtons,
                [(Instructions, "WhenUnsafe", "AddCloneToParentCommand")] = TriggerBarButtons,
                [(Instructions, "DIYMeridianFlipTrigger", "ResetProgressCommand")] = TriggerBarButtons,
                [(Instructions, "DIYMeridianFlipTrigger", "AddCloneToParentCommand")] = TriggerBarButtons,
            };

        public static IEnumerable<string> XamlFiles() =>
            Directory.GetFiles(Path.Combine(RepositoryRoot, "SequencerPlus"), "*.xaml", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(RepositoryRoot, f))
                .OrderBy(f => f, StringComparer.Ordinal);

        private enum Result { Resolved, Dead, NotChecked }

        private sealed record Use(string File, int Line, string Context, string Path, Result Result, string Reason) {
            public override string ToString() =>
                $"{File}:{Line} [{Context}] {(Path.Length == 0 ? "{Binding}" : Path)}: {Result}{(Reason.Length > 0 ? " - " + Reason : "")}";
        }

        private sealed record Context(Type? Type, string Why) {
            public string Name => Type?.Name ?? "untyped";
        }

        private sealed record Spec(string? Path, string? ElementName, string? Source, string? RelativeSource);

        [TestCaseSource(nameof(XamlFiles))]
        public void EveryBindingPath_NamesAPropertyOfItsDataContext(string file) {
            var uses = Analyze(file);
            TestContext.Out.WriteLine($"{file}: {uses.Count} bindings, {uses.Count(u => u.Result == Result.Resolved)} resolved, "
                + $"{uses.Count(u => u.Result == Result.NotChecked)} not checked, {uses.Count(u => u.Result == Result.Dead)} dead");
            foreach (var use in uses.Where(u => u.Result != Result.Resolved)) TestContext.Out.WriteLine(use);
            var dead = uses.Where(u => u.Result == Result.Dead).ToList();
            var listed = KnownDead.Keys.Where(k => k.File == file).Select(k => (k.Context, k.Path)).ToList();

            using (new AssertionScope()) {
                string.Join(Environment.NewLine, dead.Where(u => !listed.Contains((u.Context, u.Path))).Select(u => u.ToString()))
                    .Should().BeEmpty("every binding path must name a property of its data context");
                listed.Should().BeSubsetOf(dead.Select(u => (u.Context, u.Path)), "a listed dead binding that is fixed or gone leaves the list");
            }
        }

        [Test]
        public void TheBindingsChecked_AreMostOfThem() {
            var uses = XamlFiles().SelectMany(Analyze).ToList();
            var resolved = uses.Count(u => u.Result == Result.Resolved);
            TestContext.Out.WriteLine($"{uses.Count} bindings in {XamlFiles().Count()} files: {resolved} resolved, "
                + $"{uses.Count(u => u.Result == Result.NotChecked)} not checked, {uses.Count(u => u.Result == Result.Dead)} dead");

            ((double)resolved / uses.Count).Should().BeGreaterThanOrEqualTo(0.85,
                $"the test must type the data context of most bindings ({resolved} of {uses.Count} resolved)");
        }

        private static IReadOnlyList<Use> Analyze(string file) {
            var document = XDocument.Load(Path.Combine(RepositoryRoot, file), LoadOptions.SetLineInfo);
            var walker = new Walker(file, document.Root!);
            walker.Run();
            return walker.Uses.Distinct().ToList();
        }

        private sealed class Walker {
            private readonly string file;
            private readonly XElement root;
            private readonly Dictionary<string, (string Namespace, Assembly Assembly)> namespaces = new();
            private readonly Dictionary<XElement, Context> contexts = new();
            // A dictionary's keyed resources other than templates (a ControlTemplate, a panel shown through a
            // ContentPresenter) take the data context of each element that uses them by {StaticResource key}.
            private readonly Dictionary<XElement, string> resources = new();
            private readonly Dictionary<XElement, List<XElement>> resourceUsers = new();

            public List<Use> Uses { get; } = new();

            public Walker(string file, XElement root) {
                this.file = file;
                this.root = root;
                foreach (var declaration in root.DescendantsAndSelf().Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.Namespace != XNamespace.None)) {
                    if (ClrNamespace(declaration.Value) is { } clr) namespaces[declaration.Name.LocalName] = clr;
                }
                if (root.Name.LocalName != "ResourceDictionary") return;
                foreach (var child in root.Elements().Where(c => c.Name.LocalName != "DataTemplate")) {
                    if ((string?)child.Attribute(XName.Get("Key", XamlNamespace)) is string key) resources[child] = key;
                }
                foreach (var (resource, key) in resources) {
                    resourceUsers[resource] = root.Descendants()
                        .Where(e => e.Attributes().Any(a => StaticResourceKey(a.Value) == key))
                        .ToList();
                }
            }

            // The rest first, then each resource once its users' data contexts are known.
            public void Run() {
                Visit(root, RootContext());
                var pending = resources.Keys.ToList();
                while (pending.Count > 0) {
                    var ready = pending.Where(r => resourceUsers[r].All(contexts.ContainsKey)).ToList();
                    var blocked = ready.Count == 0;
                    if (blocked) ready = pending.ToList();
                    foreach (var resource in ready) {
                        pending.Remove(resource);
                        var users = resourceUsers[resource];
                        if (users.Count == 0) {
                            Visit(resource, new Context(null, $"resource {resources[resource]} is not used in this file"));
                            continue;
                        }
                        foreach (var context in users.Select(u => contexts.TryGetValue(u, out var c) ? c : new Context(null, "used inside an unused resource"))
                                .GroupBy(c => c.Type).Select(g => g.First())) {
                            Visit(resource, blocked && context.Type == null ? new Context(null, "used inside an unused resource") : context);
                        }
                    }
                }
            }

            public Context RootContext() {
                var className = (string?)root.Attribute(XName.Get("Class", XamlNamespace));
                return root.Name.LocalName == "ResourceDictionary"
                    ? new Context(null, "outside a template")
                    : new Context(null, $"the data context of {className ?? root.Name.LocalName} is set where it is used");
            }

            public void Visit(XElement element, Context context) {
                var name = element.Name.LocalName;
                if (name == "DataTemplate" || name == "HierarchicalDataTemplate") context = TemplateContext(element, context);

                var dataContext = element.Attribute("DataContext");
                if (dataContext != null && IsBinding(dataContext.Value)) {
                    var spec = ParseBinding(dataContext.Value);
                    var (type, result, reason) = Resolve(element, context, spec);
                    Record(dataContext, context, spec, result, reason);
                    context = type != null ? new Context(type, "") : new Context(null, $"DataContext {spec.Path}: {reason}");
                }
                contexts[element] = context;

                foreach (var attribute in element.Attributes()) {
                    if (attribute == dataContext || !IsBinding(attribute.Value)) continue;
                    var spec = ParseBinding(attribute.Value);
                    var (_, result, reason) = Resolve(element, context, spec);
                    Record(attribute, context, spec, result, reason);
                }
                if (name == "Binding") {
                    var spec = new Spec((string?)element.Attribute("Path"), (string?)element.Attribute("ElementName"),
                        (string?)element.Attribute("Source"), (string?)element.Attribute("RelativeSource"));
                    var (_, result, reason) = Resolve(element, context, spec);
                    Record(element, context, spec, result, reason);
                }

                foreach (var child in element.Elements()) {
                    if (element == root && resources.ContainsKey(child)) continue;
                    Visit(child, ChildContext(element, child, context));
                }
            }

            private void Record(XObject at, Context context, Spec spec, Result result, string reason) =>
                Uses.Add(new Use(file, ((IXmlLineInfo)at).LineNumber, context.Name, spec.Path ?? "", result, reason));

            private Context TemplateContext(XElement template, Context inherited) {
                var dataType = (string?)template.Attribute("DataType");
                if (dataType != null) {
                    return TypeOfMarkup(dataType) is Type type ? new Context(type, "") : new Context(null, $"DataType {dataType} is not a type here");
                }
                var key = (string?)template.Attribute(XName.Get("Key", XamlNamespace));
                if (key != null) {
                    if (key == PluginName + "_Options") return new Context(typeof(SequencerPlusPlugin), "");
                    if (key.EndsWith("_Mini", StringComparison.Ordinal)) {
                        return FindType(key[..^"_Mini".Length]) is Type type ? new Context(type, "") : new Context(null, $"{key} names another plugin's type");
                    }
                    return new Context(null, $"template {key} has no DataType");
                }
                var owner = template.Parent?.Name.LocalName ?? "";
                return owner.EndsWith(".ItemTemplate", StringComparison.Ordinal) || owner.EndsWith(".ContentTemplate", StringComparison.Ordinal)
                    || owner.EndsWith(".HeaderTemplate", StringComparison.Ordinal)
                    ? inherited
                    : new Context(null, "a DataTemplate without DataType");
            }

            private Context ChildContext(XElement parent, XElement child, Context context) {
                var name = child.Name.LocalName;
                var dot = name.IndexOf('.');
                if (dot < 0) return context;
                return name[(dot + 1)..] switch {
                    "ItemTemplate" or "ItemContainerStyle" => SourceContext(parent, "ItemsSource", items: true),
                    "ContentTemplate" => SourceContext(parent, "Content", items: false),
                    "HeaderTemplate" => SourceContext(parent, "Header", items: false),
                    _ => context
                };
            }

            private Context SourceContext(XElement owner, string property, bool items) {
                var value = (string?)owner.Attribute(property);
                if (value == null || !IsBinding(value)) return new Context(null, $"{owner.Name.LocalName}.{property} is not a binding");
                var (type, _, reason) = Resolve(owner, contexts[owner], ParseBinding(value));
                if (type == null) return new Context(null, $"{property}: {reason}");
                if (!items) return new Context(type, "");
                return ElementType(type) is Type element ? new Context(element, "") : new Context(null, $"{property} is a {type.Name}, not a typed list");
            }

            private (Type? Type, Result Result, string Reason) Resolve(XElement at, Context context, Spec spec) {
                if (spec.ElementName != null) return (null, Result.NotChecked, "ElementName=" + spec.ElementName);
                if (spec.Source != null) return (null, Result.NotChecked, "Source=" + spec.Source);
                var path = spec.Path ?? "";
                var start = context;
                if (spec.RelativeSource != null) {
                    var ancestorType = AncestorType(spec.RelativeSource);
                    if (ancestorType == null) return (null, Result.NotChecked, "RelativeSource " + spec.RelativeSource);
                    var ancestor = at.Ancestors().FirstOrDefault(a => a.Name.LocalName == ancestorType);
                    if (path.StartsWith("DataContext.", StringComparison.Ordinal)) {
                        if (ancestor == null || !contexts.TryGetValue(ancestor, out var ancestorContext)) {
                            return (null, Result.NotChecked, $"no {ancestorType} around it in this file");
                        }
                        start = ancestorContext;
                        path = path["DataContext.".Length..];
                    } else if (ancestor == root && FindType((string?)root.Attribute(XName.Get("Class", XamlNamespace)) ?? "") is Type ownClass) {
                        start = new Context(ownClass, "");
                    } else {
                        return (null, Result.NotChecked, $"a property of the {ancestorType} element");
                    }
                }
                if (path.Length == 0 || path == ".") return (start.Type, Result.Resolved, "");
                if (start.Type == null) return (null, Result.NotChecked, start.Why);
                return Walk(start.Type, path);
            }

            private Type? TypeOfMarkup(string markup) {
                var text = markup.Trim();
                if (text.StartsWith("{", StringComparison.Ordinal)) {
                    text = text[1..^1].Trim();
                    var space = text.IndexOf(' ');
                    if (space < 0) return null;
                    text = text[(space + 1)..].Trim();
                    if (text.StartsWith("TypeName=", StringComparison.Ordinal)) text = text["TypeName=".Length..].Trim();
                }
                var colon = text.IndexOf(':');
                var prefix = colon < 0 ? "" : text[..colon];
                var local = colon < 0 ? text : text[(colon + 1)..];
                return namespaces.TryGetValue(prefix, out var clr) ? clr.Assembly.GetType(clr.Namespace + "." + local) : null;
            }
        }

        private static (Type? Type, Result Result, string Reason) Walk(Type type, string path) {
            var current = type;
            foreach (var raw in SplitTopLevel(path, '.')) {
                var segment = raw.Trim();
                if (segment.StartsWith("(", StringComparison.Ordinal)) return (null, Result.NotChecked, "attached property " + segment);
                var bracket = segment.IndexOf('[');
                var name = bracket >= 0 ? segment[..bracket] : segment;
                if (name.Length > 0) {
                    var property = FindProperty(current, name);
                    if (property == null) {
                        return current.IsInterface || current == typeof(object)
                            ? (null, Result.NotChecked, $"{current.Name} has no {name}; the object behind it may")
                            : (null, Result.Dead, $"{current.FullName} has no property {name}");
                    }
                    current = property.PropertyType;
                }
                if (bracket >= 0) {
                    if (IndexedType(current) is not Type indexed) return (null, Result.NotChecked, "an indexer on " + current.Name);
                    current = indexed;
                }
            }
            return (current, Result.Resolved, "");
        }

        // WPF finds a path's property by reflection, static ones included (the panel's ExpressionList is static).
        private static PropertyInfo? FindProperty(Type type, string name) =>
            (type.IsInterface ? new[] { type }.Concat(type.GetInterfaces()) : new[] { type })
                .SelectMany(t => t.GetProperties(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy))
                .Where(p => p.Name == name && p.GetIndexParameters().Length == 0)
                .OrderByDescending(p => Depth(p.DeclaringType!))
                .FirstOrDefault();

        private static int Depth(Type type) {
            var depth = 0;
            for (var t = type; t != null; t = t.BaseType) depth++;
            return depth;
        }

        private static Type? ElementType(Type type) {
            if (type.IsArray) return type.GetElementType();
            var elements = new[] { type }.Concat(type.GetInterfaces())
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                .Select(i => i.GetGenericArguments()[0]).Distinct().ToList();
            return elements.Count == 1 ? elements[0] : null;
        }

        private static Type? IndexedType(Type type) =>
            ElementType(type)
            ?? type.GetProperties(BindingFlags.Instance | BindingFlags.Public).FirstOrDefault(p => p.GetIndexParameters().Length == 1)?.PropertyType;

        private static Type? FindType(string fullName) {
            if (fullName.Length == 0) return null;
            _ = typeof(NINA.Sequencer.Container.SequentialContainer);
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
                Type? type;
                try { type = assembly.GetType(fullName); } catch { continue; }
                if (type != null) return type;
            }
            return null;
        }

        private static (string Namespace, Assembly Assembly)? ClrNamespace(string uri) {
            if (!uri.StartsWith("clr-namespace:", StringComparison.Ordinal)) return null;
            var parts = uri["clr-namespace:".Length..].Split(';');
            var assemblyName = parts.Skip(1).Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("assembly=", StringComparison.Ordinal))?["assembly=".Length..];
            try {
                return (parts[0].Trim(), string.IsNullOrEmpty(assemblyName) ? typeof(SequencerPlusPlugin).Assembly : Assembly.Load(assemblyName));
            } catch {
                return null;
            }
        }

        private static string? StaticResourceKey(string value) {
            var text = value.Trim();
            if (!text.StartsWith("{StaticResource ", StringComparison.Ordinal) || !text.EndsWith("}", StringComparison.Ordinal)) return null;
            var key = text["{StaticResource ".Length..^1].Trim();
            return key.StartsWith("ResourceKey=", StringComparison.Ordinal) ? key["ResourceKey=".Length..].Trim() : key;
        }

        private static bool IsBinding(string value) {
            var text = value.TrimStart();
            return text.StartsWith("{Binding", StringComparison.Ordinal) && (text.Length == 8 || text[8] == ' ' || text[8] == '}' || text[8] == ',');
        }

        private static Spec ParseBinding(string text) {
            var body = text.Trim();
            body = body[1..^1].Trim()["Binding".Length..];
            string? path = null, elementName = null, source = null, relativeSource = null;
            foreach (var part in SplitTopLevel(body, ',')) {
                var item = part.Trim();
                if (item.Length == 0) continue;
                var equals = IndexOfTopLevel(item, '=');
                if (equals < 0) {
                    path = item;
                    continue;
                }
                var value = item[(equals + 1)..].Trim();
                switch (item[..equals].Trim()) {
                    case "Path": path = value; break;
                    case "ElementName": elementName = value; break;
                    case "Source": source = value; break;
                    case "RelativeSource": relativeSource = value; break;
                }
            }
            return new Spec(path, elementName, source, relativeSource);
        }

        // The element type a RelativeSource FindAncestor names, without its prefix; null for Self and TemplatedParent.
        private static string? AncestorType(string relativeSource) {
            var text = relativeSource.Trim();
            if (text.StartsWith("{", StringComparison.Ordinal)) text = text[1..^1].Trim();
            if (text.StartsWith("RelativeSource", StringComparison.Ordinal)) text = text["RelativeSource".Length..];
            foreach (var part in SplitTopLevel(text, ',')) {
                var item = part.Trim();
                if (!item.StartsWith("AncestorType", StringComparison.Ordinal)) continue;
                var value = item[(item.IndexOf('=') + 1)..].Trim();
                if (value.StartsWith("{", StringComparison.Ordinal)) {
                    value = value[1..^1].Trim();
                    value = value[(value.IndexOf(' ') + 1)..].Trim();
                }
                var colon = value.IndexOf(':');
                return colon < 0 ? value : value[(colon + 1)..];
            }
            return null;
        }

        private static IEnumerable<string> SplitTopLevel(string text, char separator) {
            var depth = 0;
            var quoted = false;
            var start = 0;
            for (var i = 0; i < text.Length; i++) {
                var c = text[i];
                if (c == '\'') quoted = !quoted;
                else if (quoted) continue;
                else if (c == '{' || c == '(' || c == '[') depth++;
                else if (c == '}' || c == ')' || c == ']') depth--;
                else if (depth == 0 && c == separator) {
                    yield return text[start..i];
                    start = i + 1;
                }
            }
            yield return text[start..];
        }

        private static int IndexOfTopLevel(string text, char wanted) {
            var depth = 0;
            var quoted = false;
            for (var i = 0; i < text.Length; i++) {
                var c = text[i];
                if (c == '\'') quoted = !quoted;
                else if (quoted) continue;
                else if (c == '{' || c == '(' || c == '[') depth++;
                else if (c == '}' || c == ')' || c == ']') depth--;
                else if (depth == 0 && c == wanted) return i;
            }
            return -1;
        }

        private static string FindRepositoryRoot() {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) {
                directory = directory.Parent;
            }
            return directory?.FullName ?? throw new DirectoryNotFoundException("SequencerPlus.sln not found above " + AppContext.BaseDirectory);
        }
    }
}
