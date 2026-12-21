using System;
using System.Collections.Generic;
using System.Text;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// 说明文字中一段的种类
	/// </summary>
	public enum TemplateDescriptionPartKind
	{
		/// <summary>普通文字</summary>
		Plain = 0,

		/// <summary>类型名（与编辑器中类型的着色一致）</summary>
		Type = 1,

		/// <summary>基本类型的关键字（int、string 等，编辑器中按关键字着色）</summary>
		Keyword = 2
	}

	/// <summary>
	/// 说明文字中的一段
	/// </summary>
	public sealed class TemplateDescriptionPart
	{
		/// <summary>文字</summary>
		public string Text { get; set; }

		/// <summary>种类</summary>
		public TemplateDescriptionPartKind Kind { get; set; }

		public override string ToString()
		{
			return this.Text;
		}
	}

	/// <summary>
	/// <para>把说明文字拆成若干段，其中的类型名单独标记出来</para>
	/// <para>用于在智能提示（补全列表的说明、悬停提示）中给类型名着色，</para>
	/// <para>判断类型的方法与编辑器中给类型着色时一致</para>
	/// </summary>
	public static class TemplateDescription
	{
		/// <summary>
		/// <para>拆分说明文字</para>
		/// <para>只处理第一行（签名），后面是文档注释，注释中的文字不当作类型</para>
		/// </summary>
		/// <param name="description">说明文字</param>
		public static List<TemplateDescriptionPart> Split(string description)
		{
			var parts = new List<TemplateDescriptionPart>();
			if (string.IsNullOrEmpty(description)) return parts;

			int limit = description.IndexOf('\n');
			if (limit < 0) limit = description.Length;

			var text = new StringBuilder();
			var kinds = new Dictionary<string, TemplateDescriptionPartKind>(StringComparer.Ordinal);
			int i = 0;
			while (i < limit)
			{
				char c = description[i];
				if (!IsIdentifierStart(c))
				{
					text.Append(c);
					i++;
					continue;
				}

				// 读取以点号连接的标识符（命名空间限定的类型名）
				var starts = new List<int>();
				var ends = new List<int>();
				var names = new List<string>();
				int end = i;
				while (end < limit)
				{
					int start = end;
					while (end < limit && IsIdentifierPart(description[end])) end++;
					if (end == start) break;
					starts.Add(start);
					ends.Add(end);
					names.Add(description.Substring(start, end - start));
					// 点号后面还有标识符时，继续读下去
					if (end + 1 < limit && description[end] == '.' && IsIdentifierStart(description[end + 1]))
					{
						end++;
						continue;
					}
					break;
				}
				if (starts.Count == 0)
				{
					text.Append(c);
					i++;
					continue;
				}

				// 名称中属于命名空间的段数（System.Text.StringBuilder 中前两段是命名空间）
				string fullName = description.Substring(starts[0], ends[starts.Count - 1] - starts[0]);
				int namespaceCount = TemplateProjectInfo.GetNamespaceSegmentCount(fullName);

				// 找出最长的、能够识别为类型的前缀
				// 例如 Order.OrderNo 中只有 Order 是类型，OrderNo 是成员名
				int typeCount = 0;
				TemplateDescriptionPartKind kind = TemplateDescriptionPartKind.Plain;
				for (int k = starts.Count; k > namespaceCount; k--)
				{
					string candidate = string.Join(".", names.ToArray(), 0, k);
					TemplateDescriptionPartKind candidateKind = GetTypeKind(candidate, kinds);
					if (candidateKind == TemplateDescriptionPartKind.Plain) continue;
					typeCount = k;
					kind = candidateKind;
					break;
				}

				if (typeCount == 0)
				{
					// 没有类型：命名空间与普通文字一样，后面可能还有类型（abc.Def 中 Def 可能是类型）
					int plainEnd = namespaceCount > 0 ? ends[namespaceCount - 1] : ends[0];
					text.Append(description, i, plainEnd - i);
					i = plainEnd;
					continue;
				}

				// 命名空间与点号都是普通文字，只有类型单独成段
				text.Append(description, i, starts[typeCount - 1] - i);
				Flush(parts, text);
				parts.Add(new TemplateDescriptionPart
				{
					Text = description.Substring(starts[typeCount - 1], ends[typeCount - 1] - starts[typeCount - 1]),
					Kind = kind
				});
				i = ends[typeCount - 1];
			}

			// 后面是文档注释，原样保留（其中的文字不当作类型）
			if (limit < description.Length) text.Append(description, limit, description.Length - limit);

			Flush(parts, text);
			return parts;
		}

		/// <summary>
		/// 把累积的文字作为一段加入结果
		/// </summary>
		private static void Flush(List<TemplateDescriptionPart> parts, StringBuilder text)
		{
			if (text.Length == 0) return;
			parts.Add(new TemplateDescriptionPart { Text = text.ToString(), Kind = TemplateDescriptionPartKind.Plain });
			text.Length = 0;
		}

		/// <summary>
		/// <para>判断一个名称是不是类型</para>
		/// <para>基本类型（int、string 等）在编辑器中按关键字着色，其余类型按类型着色</para>
		/// </summary>
		private static TemplateDescriptionPartKind GetTypeKind(string name, Dictionary<string, TemplateDescriptionPartKind> cache)
		{
			if (string.IsNullOrEmpty(name)) return TemplateDescriptionPartKind.Plain;

			TemplateDescriptionPartKind kind;
			if (cache.TryGetValue(name, out kind)) return kind;

			kind = TemplateDescriptionPartKind.Plain;
			if (AScriptSymbols.IsPredefinedType(name))
			{
				kind = TemplateDescriptionPartKind.Keyword;
			}
			else if (IsTypeName(name))
			{
				kind = TemplateDescriptionPartKind.Type;
			}
			cache[name] = kind;
			return kind;
		}

		/// <summary>
		/// <para>判断一个名称是不是类型名</para>
		/// <para>与编辑器中给类型着色时使用同样的依据：内置的类型表、项目中的类型、加载得到的类型；</para>
		/// <para>限定名的命名空间前缀必须与类型所在的命名空间一致，</para>
		/// <para>这样命名空间（例如 System.Text）中的名称不会被当成类型</para>
		/// </summary>
		private static bool IsTypeName(string name)
		{
			if (string.IsNullOrEmpty(name)) return false;
			// 类型名一般以大写字母开头，小写的多半是变量名或参数名，不必再查
			if (!char.IsUpper(name[0]) && name.IndexOf('.') < 0) return false;
			return TemplateProjectInfo.IsTypeName(name);
		}

		private static bool IsIdentifierStart(char c)
		{
			return char.IsLetter(c) || c == '_';
		}

		private static bool IsIdentifierPart(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
