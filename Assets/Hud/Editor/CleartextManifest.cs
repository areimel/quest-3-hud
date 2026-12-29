using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace Hud.Editor
{
    /// <summary>
    /// Lets the app talk plain HTTP, which Android blocks by default. It is for the owner's own
    /// server on the local network, which Scan mode can send pictures to and which has no certificate.
    /// </summary>
    public sealed class CleartextManifest : IPostGenerateGradleAndroidProject
    {
        const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
        const string Attribute = "usesCleartextTraffic";

        public int callbackOrder { get { return 100; } }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath)) return;

            var doc = new XmlDocument();
            doc.Load(manifestPath);
            XmlElement manifest = doc.DocumentElement;
            if (manifest == null) return;

            foreach (XmlNode node in manifest.ChildNodes)
            {
                var application = node as XmlElement;
                if (application == null || application.Name != "application") continue;
                if (application.GetAttribute(Attribute, AndroidNamespace) == "true") return;

                application.SetAttribute(Attribute, AndroidNamespace, "true");
                doc.Save(manifestPath);
                return;
            }
        }
    }
}
