using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace GamutSetup
{
    public sealed class Release
    {
        public Version Version;
        public string Url, Hash;
        public long Size;
    }

    public static class Online
    {
        const string Repository = "flytrap-dev/gamut";
        const string Feed = "https://api.github.com/repos/" + Repository + "/releases/latest";
        const string Downloads = "https://github.com/" + Repository + "/releases/download/";
        const long LargestSetup = 300000000;

        static HttpWebResponse Open(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(address);
            request.UserAgent = "Gamut";
            request.Timeout = request.ReadWriteTimeout = 20000;
            return (HttpWebResponse)request.GetResponse();
        }

        public static Release Latest()
        {
            try
            {
                using (var response = Open(Feed))
                using (var reader = new StreamReader(response.GetResponseStream()))
                    return Read(new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd()));
            }
            catch (WebException error) when ((error.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound) { return null; }
            catch (Exception error) when (error is WebException || error is IOException || error is ArgumentException || error is InvalidOperationException || error is KeyNotFoundException || error is InvalidCastException)
            {
                throw new SetupException("Could not reach GitHub. Check your connection and try again.");
            }
        }

        static Release Read(Dictionary<string, object> json)
        {
            if (!Version.TryParse(((string)json["tag_name"]).TrimStart('v'), out var version)) return null;
            var name = $"GamutSetup-{version}.exe";
            var asset = ((System.Collections.IEnumerable)json["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (string)a["name"] == name);
            if (asset == null) return null;
            var url = (string)asset["browser_download_url"];
            var digest = asset.TryGetValue("digest", out var value) ? value as string ?? "" : "";
            var size = Convert.ToInt64(asset["size"]);
            if (!url.StartsWith(Downloads, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal) || size <= 0 || size > LargestSetup) return null;
            return new Release { Version = version, Url = url, Hash = digest.Substring(7), Size = size };
        }

        public static string Download(Release release, Action<double, string> report)
        {
            var folder = Path.Combine(Path.GetTempPath(), "Gamut-update", Guid.NewGuid().ToString("N"));
            var path = Path.Combine(folder, $"GamutSetup-{release.Version}.exe");
            try
            {
                Directory.CreateDirectory(folder);
                using (var response = Open(release.Url))
                using (var input = response.GetResponseStream())
                using (var output = File.Create(path))
                {
                    var buffer = new byte[128 * 1024];
                    long done = 0;
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) > 0 && done <= release.Size)
                    {
                        output.Write(buffer, 0, count);
                        done += count;
                        report((double)done / release.Size, $"Downloading version {release.Version}");
                    }
                }
                using (var sha = SHA256.Create())
                using (var file = File.OpenRead(path))
                    if (string.Equals(BitConverter.ToString(sha.ComputeHash(file)).Replace("-", ""), release.Hash, StringComparison.OrdinalIgnoreCase)) return path;
            }
            catch (Exception error) when (error is WebException || error is IOException || error is UnauthorizedAccessException)
            {
                throw new SetupException("The download did not finish. Nothing was changed, so you can try again.");
            }
            File.Delete(path);
            throw new SetupException("The download was damaged, so it was thrown away. Try again.");
        }
    }
}
