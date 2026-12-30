using System.IO;
using System.Xml;
using UnityEditor.Android;

namespace Hud.Editor
{
    /// <summary>
    /// Declares that the app uses the headset's system keyboard overlay, which is what lets
    /// TouchScreenKeyboard open over an immersive app on Quest (used for notes and place search).
    /// </summary>
    public sealed class SystemKeyboardManifest : IPostGenerateGradleAndroidProject
    {
        const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
        const string Feature = "oculus.software.overlay_keyboard";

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
                var existing = node as XmlElement;
                if (existing != null && existing.Name == "uses-feature" && existing.GetAttribute("name", AndroidNamespace) == Feature) return;
            }

            XmlElement feature = doc.CreateElement("uses-feature");
            feature.SetAttribute("name", AndroidNamespace, Feature);
            feature.SetAttribute("required", AndroidNamespace, "false");
            manifest.AppendChild(feature);
            doc.Save(manifestPath);
        }
    }
}
