using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>极简的 JSON 解析器</para>
	/// <para>只用于读取 obj/project.assets.json，不依赖任何第三方库</para>
	/// </summary>
	internal static class MiniJson
	{
		/// <summary>
		/// 解析 JSON 文本
		/// </summary>
		/// <param name="text">JSON 文本</param>
		/// <returns>对象（Dictionary&lt;string, object&gt;）、数组（List&lt;object&gt;）、字符串、数字、布尔或 null</returns>
		public static object Parse(string text)
		{
			if (string.IsNullOrEmpty(text)) return null;
			int index = 0;
			object result = ParseValue(text, ref index);
			return result;
		}

		private static object ParseValue(string text, ref int index)
		{
			SkipWhitespace(text, ref index);
			if (index >= text.Length) return null;
			char c = text[index];
			switch (c)
			{
				case '{': return ParseObject(text, ref index);
				case '[': return ParseArray(text, ref index);
				case '"': return ParseString(text, ref index);
				case 't':
					index += 4;
					return true;
				case 'f':
					index += 5;
					return false;
				case 'n':
					index += 4;
					return null;
				default:
					return ParseNumber(text, ref index);
			}
		}

		private static Dictionary<string, object> ParseObject(string text, ref int index)
		{
			var result = new Dictionary<string, object>(StringComparer.Ordinal);
			index++; // {
			while (index < text.Length)
			{
				SkipWhitespace(text, ref index);
				if (index >= text.Length) break;
				if (text[index] == '}') { index++; break; }
				if (text[index] == ',') { index++; continue; }
				if (text[index] != '"') { index++; continue; }
				string name = ParseString(text, ref index);
				SkipWhitespace(text, ref index);
				if (index < text.Length && text[index] == ':') index++;
				result[name] = ParseValue(text, ref index);
			}
			return result;
		}

		private static List<object> ParseArray(string text, ref int index)
		{
			var result = new List<object>();
			index++; // [
			while (index < text.Length)
			{
				SkipWhitespace(text, ref index);
				if (index >= text.Length) break;
				if (text[index] == ']') { index++; break; }
				if (text[index] == ',') { index++; continue; }
				result.Add(ParseValue(text, ref index));
			}
			return result;
		}

		private static string ParseString(string text, ref int index)
		{
			var builder = new StringBuilder();
			index++; // "
			while (index < text.Length)
			{
				char c = text[index];
				if (c == '"') { index++; break; }
				if (c == '\\' && index + 1 < text.Length)
				{
					index++;
					char escape = text[index];
					switch (escape)
					{
						case 'n': builder.Append('\n'); break;
						case 'r': builder.Append('\r'); break;
						case 't': builder.Append('\t'); break;
						case 'b': builder.Append('\b'); break;
						case 'f': builder.Append('\f'); break;
						case 'u':
							if (index + 4 < text.Length)
							{
								int code;
								if (int.TryParse(text.Substring(index + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
								{
									builder.Append((char)code);
									index += 4;
								}
							}
							break;
						default: builder.Append(escape); break;
					}
					index++;
					continue;
				}
				builder.Append(c);
				index++;
			}
			return builder.ToString();
		}

		private static object ParseNumber(string text, ref int index)
		{
			int start = index;
			while (index < text.Length && "+-0123456789.eE".IndexOf(text[index]) >= 0) index++;
			string value = text.Substring(start, index - start);
			double number;
			if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return number;
			return value;
		}

		private static void SkipWhitespace(string text, ref int index)
		{
			while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
		}
	}
}
