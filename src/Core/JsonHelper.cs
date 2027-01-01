using System;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;

namespace HwGpuMonitor
{
    internal static class JsonHelper
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer
        {
            MaxJsonLength = 32 * 1024 * 1024
        };

        public static string SerializePretty(object value)
        {
            string compact = Serializer.Serialize(value);
            return FormatJson(compact);
        }

        public static List<Dictionary<string, object>> DeserializeList(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<Dictionary<string, object>>();

            object parsed = Serializer.DeserializeObject(json);
            object[] arr = parsed as object[];
            if (arr == null)
                return new List<Dictionary<string, object>>();

            var result = new List<Dictionary<string, object>>(arr.Length);
            foreach (object item in arr)
            {
                var dict = item as Dictionary<string, object>;
                if (dict != null)
                    result.Add(dict);
            }
            return result;
        }

        private static string FormatJson(string json)
        {
            var sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inString = false;
            bool escaped = false;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (inString)
                {
                    sb.Append(ch);
                    if (escaped)
                    {
                        escaped = false;
                    }
                    else if (ch == '\\')
                    {
                        escaped = true;
                    }
                    else if (ch == '"')
                    {
                        inString = false;
                    }
                    continue;
                }

                switch (ch)
                {
                    case '"':
                        inString = true;
                        sb.Append(ch);
                        break;
                    case '{':
                    case '[':
                        sb.Append(ch);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        {
                            sb.Append(json[++i]);
                        }
                        else
                        {
                            indent++;
                            sb.AppendLine();
                            sb.Append(' ', indent * 2);
                        }
                        break;
                    case '}':
                    case ']':
                        indent = Math.Max(0, indent - 1);
                        sb.AppendLine();
                        sb.Append(' ', indent * 2);
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(' ', indent * 2);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                            sb.Append(ch);
                        break;
                }
            }

            return sb.ToString();
        }
    }
}
