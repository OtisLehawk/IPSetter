using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace IPSetter
{
    // Comments on scanned devices, keyed by MAC address (or by IP when there is no MAC).
    public class CommentStore
    {
        private readonly string path;
        private readonly Dictionary<string, string> comments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public CommentStore(string path)
        {
            this.path = path;
            if (!File.Exists(path)) return;
            try
            {
                foreach (XElement entry in XDocument.Load(path).Root.Elements("comment"))
                    comments[(string)entry.Attribute("key") ?? ""] = entry.Value;
            }
            catch (XmlException)
            {
                // Keep a copy of the unreadable file so saving does not destroy it.
                File.Copy(path, path + ".damaged", true);
            }
        }

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IPSetter", "comments.xml");
            }
        }

        public string Get(string key)
        {
            string text;
            return comments.TryGetValue(key, out text) ? text : "";
        }

        public void Set(string key, string text)
        {
            if (string.IsNullOrEmpty(text)) comments.Remove(key);
            else comments[key] = text;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            XDocument document = new XDocument(new XElement("comments",
                comments.Select(c => new XElement("comment", new XAttribute("key", c.Key), c.Value))));

            // Write beside the old file first, so a crash cannot leave it half written.
            string temporary = path + ".new";
            document.Save(temporary);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }
}
