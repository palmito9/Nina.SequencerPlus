using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using NINA.Core.Locale;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.Container.ExecutionStrategy;
using NINA.Sequencer.SequenceItem.Utility;

namespace NINA.Plugin.SequencerPlus {

    // Sequencer+ 4 has no Template by Reference: NINA 3.3's Linked Template is its counterpart. When a sequence or a
    // template opens, each reference is replaced, before NINA creates it, according to its template's top container:
    //   - Constant/Variable Container: a copy of the template. In a linked template the container's variables reach
    //     nothing outside it; the copy enters them into the instruction set around it, as v3's reference did.
    //   - target container: a copy too, as NINA has no linked target templates.
    //   - anything else: a NINA Linked Template to the same template file.
    // Templates are looked up in the templates folder and named as NINA names them, so the result does not depend on
    // NINA's template list, which loads in the background and can be incomplete when a sequence opens.
    internal static class TemplateReferenceConversion {

        internal const string ReferenceType = "NINA.Plugin.SequencerPlus.TemplateByReference, NINA.Plugin.SequencerPlus";
        private const string TemplateFileExtension = ".template.json";
        // The names of the templates copied around a reference found inside a copy, for the cycle check.
        private const string ChainProperty = "SequencerPlusTemplateChain";

        private static readonly string LinkedTemplateType = TypeString(typeof(LinkedTemplateContainer));
        private static readonly string SequentialContainerType = TypeString(typeof(SequentialContainer));
        private static readonly string SequentialStrategyType = TypeString(typeof(SequentialStrategy));
        private const string ItemListType = "System.Collections.ObjectModel.ObservableCollection`1[[NINA.Sequencer.SequenceItem.ISequenceItem, NINA.Sequencer]], System.ObjectModel";
        private static readonly string AnnotationType = TypeString(typeof(Annotation));
        private static readonly string TargetContainerType = TypeString(typeof(DeepSkyObjectContainer));
        private static readonly string RootContainerType = TypeString(typeof(SequenceRootContainer));
        private const string ConstantVariableContainerType = "NINA.Plugin.SequencerPlus.CVContainer, NINA.Plugin.SequencerPlus";

        internal static Func<string> UserTemplatesFolder = () => SequencerPlusPlugin.ProfileService?.ActiveProfile?.SequenceSettings?.SequencerTemplatesFolder;
        internal static Func<string> DefaultTemplatesFolder = () => Path.Combine(CoreUtil.APPLICATIONDIRECTORY, "Sequencer", "Examples");
        internal static Action<string> ShowWarning = message => Notification.ShowWarning(message);

        private static long copies;
        private static readonly ConcurrentDictionary<string, TemplateInfo> templateCache = new ConcurrentDictionary<string, TemplateInfo>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, byte> warnedTemplateFiles = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

        private static string TypeString(Type type) => type.FullName + ", " + type.Assembly.GetName().Name;

        // Rewrites the reference's JSON in place, so that every later upgrade stage sees what NINA creates.
        public static JObject Convert(JObject reference, string sourcePath) {
            string name = reference["TemplateName"]?.Type == JTokenType.String ? (string)reference["TemplateName"] : null;

            var enclosing = new HashSet<string>(StringComparer.Ordinal);
            if (reference[ChainProperty] is JArray chain) {
                foreach (JToken entry in chain) {
                    if (entry.Type == JTokenType.String) enclosing.Add((string)entry);
                }
            }
            reference.Remove(ChainProperty);
            string sourceTemplate = TemplateNameOfFile(sourcePath);
            if (sourceTemplate != null) enclosing.Add(sourceTemplate);
            bool ownLists = OwnList(reference, "Conditions") != null || OwnList(reference, "Triggers") != null;

            if (string.IsNullOrEmpty(name)) {
                ReplaceWithLinkedTemplate(reference, TemplateReferenceSourceKind.User, string.Empty, string.Empty);
                return reference;
            }

            var index = new TemplateIndex(UserTemplatesFolder(), DefaultTemplatesFolder());
            if (!index.TryFind(name, out TemplateFile file)) {
                Logger.Warning($"Template by Reference: the template '{name}' was not found in '{index.UserRoot}'; it becomes a Linked Template that NINA shows as missing");
                ReplaceWithLinkedTemplate(reference, TemplateReferenceSourceKind.User, name + TemplateFileExtension, name);
                return reference;
            }

            if (ClosesCycle(name, enclosing, index)) {
                Logger.Warning($"Template by Reference: the reference to '{name}' in '{sourcePath}' is left out{(ownLists ? ", with its own conditions and triggers," : "")} as its templates would contain each other without end");
                ReplaceWithNote(reference, $"Template by Reference to \"{name}\" left out: its templates would contain each other without end.");
                return reference;
            }

            if (file.Info.TopType == ConstantVariableContainerType || file.Info.TopType == TargetContainerType) {
                bool target = file.Info.TopType == TargetContainerType;
                ReplaceWithCopy(reference, file, name, enclosing);
                Logger.Info($"Template by Reference: the reference to '{name}' in '{sourcePath}' is now a copy of the template ({(target ? "target container" : "Constant/Variable Container")}){(ownLists ? ", which takes on the reference's own conditions and triggers" : "")}");
                WarnCopied(sourcePath, name, target);
                return reference;
            }

            ReplaceWithLinkedTemplate(reference, file.Kind, Path.GetRelativePath(file.Root, file.Path), name);
            if (ownLists) {
                Logger.Info($"Template by Reference: the reference to '{name}' in '{sourcePath}' is now a Linked Template, in a Sequential Instruction Set that keeps the reference's own conditions and triggers");
            } else {
                Logger.Debug($"Template by Reference: the reference to '{name}' is now a Linked Template");
            }
            return reference;
        }

        private static string TemplateNameOfFile(string path) {
            if (string.IsNullOrEmpty(path) || !path.EndsWith(TemplateFileExtension, StringComparison.OrdinalIgnoreCase)) return null;
            return TemplateIndex.UserTemplateName(path);
        }

        // True when the template reaches, through its own references, a template the reference is already inside of.
        private static bool ClosesCycle(string name, ISet<string> enclosing, TemplateIndex index) {
            if (enclosing.Count == 0) return false;
            if (enclosing.Contains(name)) return true;
            var seen = new HashSet<string>(StringComparer.Ordinal) { name };
            var pending = new Queue<string>();
            pending.Enqueue(name);
            while (pending.Count > 0) {
                if (!index.TryFind(pending.Dequeue(), out TemplateFile file)) continue;
                foreach (string next in file.Info.References) {
                    if (enclosing.Contains(next)) return true;
                    if (seen.Add(next)) pending.Enqueue(next);
                }
            }
            return false;
        }

        // NINA keeps no conditions or triggers on a linked template (it drops them on load and save). A reference that
        // has its own becomes a Sequential Instruction Set holding them and the linked template, which then repeats
        // and reacts as the reference did.
        private static void ReplaceWithLinkedTemplate(JObject reference, TemplateReferenceSourceKind kind, string relativePath, string name) {
            var linked = new JObject();
            bool wrapped = OwnList(reference, "Conditions") != null || OwnList(reference, "Triggers") != null;
            if (wrapped) {
                if (reference["$id"]?.Type == JTokenType.String) linked["$id"] = (string)reference["$id"] + NextSuffix();
            } else {
                CopyId(reference, linked);
            }
            linked["$type"] = LinkedTemplateType;
            linked["Strategy"] = new JObject { ["$type"] = SequentialStrategyType };
            linked["Name"] = LinkedTemplateName(name);
            linked["TemplateReference"] = new JObject {
                ["SourceKind"] = (int)kind,
                ["RelativePath"] = TemplateReference.NormalizeRelativePath(relativePath),
                ["DisplayName"] = name
            };
            if (!wrapped) {
                linked["Parent"] = reference["Parent"]?.DeepClone();
                linked["ErrorBehavior"] = reference["ErrorBehavior"]?.DeepClone() ?? 0;
                linked["Attempts"] = reference["Attempts"]?.DeepClone() ?? 1;
                ReplaceContent(reference, linked);
                return;
            }
            linked["Parent"] = reference["$id"] != null ? new JObject { ["$ref"] = reference["$id"].DeepClone() } : null;
            linked["ErrorBehavior"] = 0;
            linked["Attempts"] = 1;

            var set = new JObject();
            CopyId(reference, set);
            set["$type"] = SequentialContainerType;
            set["Strategy"] = new JObject { ["$type"] = SequentialStrategyType };
            if (reference["Conditions"] != null) set["Conditions"] = reference["Conditions"].DeepClone();
            set["IsExpanded"] = true;
            var items = reference["Items"] is JObject list ? (JObject)list.DeepClone() : new JObject { ["$type"] = ItemListType };
            items["$values"] = new JArray(linked);
            set["Items"] = items;
            if (reference["Triggers"] != null) set["Triggers"] = reference["Triggers"].DeepClone();
            set["Parent"] = reference["Parent"]?.DeepClone();
            set["ErrorBehavior"] = reference["ErrorBehavior"]?.DeepClone() ?? 0;
            set["Attempts"] = reference["Attempts"]?.DeepClone() ?? 1;
            ReplaceContent(reference, set);
        }

        // The reference's own conditions or triggers, when it has any.
        private static JArray OwnList(JObject reference, string list) =>
            reference[list]?["$values"] is JArray values && values.Count > 0 ? values : null;

        private static string LinkedTemplateName(string name) {
            if (string.IsNullOrEmpty(name)) return Loc.Instance["Lbl_SequenceContainer_LinkedTemplateContainer_Name"];
            try {
                string format = Loc.Instance["Lbl_SequenceContainer_LinkedTemplateContainer_DisplayName"];
                return string.IsNullOrEmpty(format) || !format.Contains("{0}") ? name : string.Format(format, name);
            } catch (FormatException) {
                return name;
            }
        }

        private static void ReplaceWithNote(JObject reference, string text) {
            var note = new JObject();
            CopyId(reference, note);
            note["$type"] = AnnotationType;
            note["Text"] = text;
            note["Parent"] = reference["Parent"]?.DeepClone();
            note["ErrorBehavior"] = 0;
            note["Attempts"] = 1;
            ReplaceContent(reference, note);
        }

        private static void ReplaceWithCopy(JObject reference, TemplateFile file, string name, ISet<string> enclosing) {
            JObject copy = JObject.Parse(file.Info.Text);
            RenameIds(copy, reference["$id"]?.Type == JTokenType.String ? (string)reference["$id"] : null);
            // NINA names a user template after its file, and a drop from the template list gives the copy that name.
            if (file.Kind == TemplateReferenceSourceKind.User) copy["Name"] = name;
            copy["Parent"] = reference["Parent"]?.DeepClone();
            // A reference whose own error handling was set keeps it on the copy, which now runs in its place.
            if (reference["ErrorBehavior"] is JValue errorBehavior && errorBehavior.Type == JTokenType.Integer && (long)errorBehavior != 0) {
                copy["ErrorBehavior"] = errorBehavior.DeepClone();
            }
            if (reference["Attempts"] is JValue attempts && attempts.Type == JTokenType.Integer && (long)attempts != 1) {
                copy["Attempts"] = attempts.DeepClone();
            }
            var chain = new JArray(enclosing.Append(name).Distinct(StringComparer.Ordinal).ToArray());
            foreach (JObject nested in copy.Descendants().OfType<JObject>().ToList()) {
                if (nested["$type"]?.Type == JTokenType.String && (string)nested["$type"] == ReferenceType) {
                    nested[ChainProperty] = chain.DeepClone();
                }
            }
            // The reference's own conditions and triggers join the copy's, which now runs in its place. They refer
            // to the reference's id as their parent, which the copy has taken.
            AppendOwnList(reference, copy, "Conditions");
            AppendOwnList(reference, copy, "Triggers");
            ReplaceContent(reference, copy);
        }

        private static void AppendOwnList(JObject reference, JObject copy, string list) {
            JArray own = OwnList(reference, list);
            if (own == null) return;
            if (copy[list]?["$values"] is JArray values) {
                foreach (JToken entry in own) values.Add(entry.DeepClone());
            } else {
                copy[list] = reference[list].DeepClone();
            }
        }

        private static string NextSuffix() => "-sp" + Interlocked.Increment(ref copies).ToString(CultureInfo.InvariantCulture);

        // The template file numbers its objects from 1, as the sequence does; Newtonsoft refuses a second object with
        // an id already read. The copy takes the reference's id, the rest of its ids get a suffix.
        private static void RenameIds(JObject copy, string topId) {
            string suffix = NextSuffix();
            var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
            List<JObject> objects = copy.DescendantsAndSelf().OfType<JObject>().ToList();
            foreach (JObject o in objects) {
                if (o["$id"] is JValue id && id.Type == JTokenType.String) {
                    string old = (string)id;
                    string fresh = ReferenceEquals(o, copy) && topId != null ? topId : old + suffix;
                    renamed[old] = fresh;
                    id.Value = fresh;
                }
            }
            foreach (JObject o in objects) {
                if (o["$ref"] is JValue reference && reference.Type == JTokenType.String && renamed.TryGetValue((string)reference, out string fresh)) {
                    reference.Value = fresh;
                }
            }
        }

        private static void CopyId(JObject from, JObject to) {
            if (from["$id"] != null) to["$id"] = from["$id"].DeepClone();
        }

        private static void ReplaceContent(JObject target, JObject source) {
            target.RemoveAll();
            foreach (JProperty property in source.Properties().ToList()) {
                property.Remove();
                target.Add(property);
            }
        }

        // A sequence warns each time it opens: until it is saved, every open copies the template as it is then.
        // A template file warns once per session, as NINA reloads every template whenever the folder changes.
        private static void WarnCopied(string sourcePath, string name, bool target) {
            string template = TemplateNameOfFile(sourcePath);
            if (template != null && !warnedTemplateFiles.TryAdd(sourcePath, 0)) return;
            string subject = template != null ? $"In template \"{template}\", the Template by Reference to \"{name}\""
                : !string.IsNullOrEmpty(sourcePath) ? $"In \"{Path.GetFileNameWithoutExtension(sourcePath)}\", the Template by Reference to \"{name}\""
                : $"The Template by Reference to \"{name}\"";
            string reason = target
                ? " is now a copy of the template, because NINA has no linked target templates."
                : " is now a copy of the template: as a NINA linked template, its Constant/Variable Container would keep its variables to itself.";
            ShowWarning(subject + reason + " Once saved, changes to the template no longer reach it.");
        }

        // Finds the file of the template a Template by Reference names, as Convert does; null when there is none.
        internal static Func<string, string> TemplateFileFinder() {
            var index = new TemplateIndex(UserTemplatesFolder(), DefaultTemplatesFolder());
            return name => index.TryFind(name, out TemplateFile file) ? file.Path : null;
        }

        internal static void ResetForTests() {
            templateCache.Clear();
            warnedTemplateFiles.Clear();
        }

        private sealed class TemplateInfo {
            public DateTime Written;
            public long Length;
            public string TopType;
            public string Name;
            public string[] References;
            public string Text;
        }

        private sealed class TemplateFile {
            public TemplateFile(string path, string root, TemplateReferenceSourceKind kind, TemplateInfo info) {
                Path = path;
                Root = root;
                Kind = kind;
                Info = info;
            }

            public string Path { get; }
            public string Root { get; }
            public TemplateReferenceSourceKind Kind { get; }
            public TemplateInfo Info { get; }
        }

        // The templates NINA lists (TemplateController): user templates in the templates folder and its subfolders,
        // named after their file; NINA's examples, named by their content. Files NINA skips are skipped here too.
        private sealed class TemplateIndex {
            private readonly Dictionary<string, List<string>> userFiles = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            private readonly string defaultRoot;
            private string[] defaultFiles;

            public TemplateIndex(string userRoot, string defaultRoot) {
                UserRoot = userRoot;
                this.defaultRoot = defaultRoot;
                if (string.IsNullOrEmpty(userRoot)) {
                    Logger.Warning("Template by Reference: the templates folder is not known");
                    return;
                }
                try {
                    if (!Directory.Exists(userRoot)) return;
                    foreach (string file in Directory.GetFiles(userRoot, "*" + TemplateFileExtension, SearchOption.AllDirectories)) {
                        string name = UserTemplateName(file);
                        if (!userFiles.TryGetValue(name, out List<string> files)) userFiles[name] = files = new List<string>();
                        files.Add(file);
                    }
                } catch (Exception ex) {
                    Logger.Warning($"Template by Reference: the templates folder '{userRoot}' could not be listed: {ex.Message}");
                }
            }

            public string UserRoot { get; }

            public static string UserTemplateName(string path) => new FileInfo(path).Name.Replace(TemplateFileExtension, "");

            private string[] DefaultFiles {
                get {
                    if (defaultFiles != null) return defaultFiles;
                    try {
                        defaultFiles = !string.IsNullOrEmpty(defaultRoot) && Directory.Exists(defaultRoot)
                            ? Directory.GetFiles(defaultRoot, "*" + TemplateFileExtension)
                            : System.Array.Empty<string>();
                    } catch (Exception ex) {
                        Logger.Warning($"Template by Reference: NINA's template folder '{defaultRoot}' could not be listed: {ex.Message}");
                        defaultFiles = System.Array.Empty<string>();
                    }
                    return defaultFiles;
                }
            }

            // In v3's order: NINA's examples, then the user's templates (TemplateControllerLite.Templates).
            public bool TryFind(string name, out TemplateFile found) {
                foreach (string path in DefaultFiles) {
                    TemplateInfo info = ReadTemplate(path);
                    if (info != null && string.Equals(info.Name, name, StringComparison.Ordinal)) {
                        found = new TemplateFile(path, defaultRoot, TemplateReferenceSourceKind.Default, info);
                        return true;
                    }
                }
                if (userFiles.TryGetValue(name, out List<string> files)) {
                    foreach (string path in files) {
                        TemplateInfo info = ReadTemplate(path);
                        if (info != null) {
                            found = new TemplateFile(path, UserRoot, TemplateReferenceSourceKind.User, info);
                            return true;
                        }
                    }
                }
                found = null;
                return false;
            }

            private static TemplateInfo ReadTemplate(string path) {
                try {
                    var file = new FileInfo(path);
                    if (templateCache.TryGetValue(path, out TemplateInfo known) && known.Written == file.LastWriteTimeUtc && known.Length == file.Length) {
                        return known.TopType == null ? null : known;
                    }
                    string text = File.ReadAllText(path);
                    JObject json = JObject.Parse(text);
                    string topType = json["$type"]?.Type == JTokenType.String ? (string)json["$type"] : null;
                    var info = new TemplateInfo {
                        Written = file.LastWriteTimeUtc,
                        Length = file.Length,
                        TopType = topType == RootContainerType ? null : topType,
                        Name = json["Name"]?.Type == JTokenType.String ? (string)json["Name"] : null,
                        References = json.Descendants().OfType<JObject>()
                            .Where(o => o["$type"]?.Type == JTokenType.String && (string)o["$type"] == ReferenceType && o["TemplateName"]?.Type == JTokenType.String)
                            .Select(o => (string)o["TemplateName"]).Distinct(StringComparer.Ordinal).ToArray(),
                        Text = text
                    };
                    templateCache[path] = info;
                    return info.TopType == null ? null : info;
                } catch (Exception ex) {
                    Logger.Warning($"Template by Reference: the template file '{path}' could not be read: {ex.Message}");
                    return null;
                }
            }
        }
    }
}
