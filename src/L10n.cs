using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;

namespace HozDragonCreatorTweaker
{
    /// <summary>语言文件：lang/&lt;code&gt;.json，扁平 key → 文本。缺失的 key 直接显示 key 本身。</summary>
    internal static class L10n
    {
        public const string DefaultLanguage = "zh-CN";

        static readonly Dictionary<string, string> map = new Dictionary<string, string>();
        static ManualLogSource log;

        public static string Current { get; private set; }
        public static string TextDir { get; private set; }

        public static void Load(ManualLogSource logger, string language)
        {
            log = logger;
            map.Clear();

            TextDir = Path.Combine(Paths.ConfigPath, "HozDragonCreatorTweaker", "lang");
            CopyBundledFiles();
            Current = string.IsNullOrEmpty(language) ? DefaultLanguage : language;

            string path = Path.Combine(TextDir, Current + ".json");
            if (!File.Exists(path))
            {
                if (log != null) log.LogWarning("[i18n] missing language file " + path);
                Current = DefaultLanguage;
                path = Path.Combine(TextDir, Current + ".json");
            }

            if (File.Exists(path))
            {
                try
                {
                    ParseFlat(File.ReadAllText(path, Encoding.UTF8));
                }
                catch (Exception e)
                {
                    if (log != null) log.LogWarning("[i18n] parse failed " + path + ": " + e.Message);
                }
            }

            if (log != null) log.LogInfo("[i18n] " + Current + " → " + map.Count + " entries");
        }

        /// <summary>把插件目录里的 lang/*.json 复制到配置目录，已存在的不覆盖。</summary>
        static void CopyBundledFiles()
        {
            try
            {
                string here = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string src = Path.Combine(here ?? ".", "lang");
                if (!Directory.Exists(src)) return;

                Directory.CreateDirectory(TextDir);
                foreach (string f in Directory.GetFiles(src, "*.json"))
                {
                    string dst = Path.Combine(TextDir, Path.GetFileName(f));
                    if (!File.Exists(dst)) File.Copy(f, dst);
                }
            }
            catch (Exception e)
            {
                if (log != null) log.LogWarning("[i18n] copy language files failed: " + e.Message);
            }
        }

        public static string[] AvailableLanguages()
        {
            try
            {
                if (!Directory.Exists(TextDir)) return new string[0];
                string[] files = Directory.GetFiles(TextDir, "*.json");
                for (int i = 0; i < files.Length; i++) files[i] = Path.GetFileNameWithoutExtension(files[i]);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                return files;
            }
            catch (Exception)
            {
                return new string[0];
            }
        }

        public static string T(string key)
        {
            string v;
            return map.TryGetValue(key, out v) ? v : key;
        }

        // 只处理扁平对象：{"k": "v", ...}，支持 \" \\ \n \r \t \uXXXX
        static void ParseFlat(string json)
        {
            int i = 0;
            int n = json.Length;
            SkipWs(json, ref i);
            if (i >= n || json[i] != '{') throw new FormatException("expect {");
            i++;

            while (i < n)
            {
                SkipWs(json, ref i);
                if (i < n && json[i] == '}') return;
                if (i >= n || json[i] != '"') throw new FormatException("expect key at " + i);

                string key = ReadString(json, ref i);
                SkipWs(json, ref i);
                if (i >= n || json[i] != ':') throw new FormatException("expect : at " + i);
                i++;
                SkipWs(json, ref i);
                if (i >= n || json[i] != '"') throw new FormatException("expect value at " + i);

                map[key] = ReadString(json, ref i);

                SkipWs(json, ref i);
                if (i < n && json[i] == ',') i++;
            }
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static string ReadString(string s, ref int i)
        {
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 <= s.Length)
                        {
                            sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                        }
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("unterminated string");
        }
    }
}
