using System;
using System.Collections.Generic;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>表达式解析出的类型</para>
	/// <para>程序集中的类型用 ClrType 表示；项目自身的类型在 VS 中无法加载程序集，用 TypeName 表示</para>
	/// </summary>
	public sealed class ScriptTypeReference
	{
		/// <summary>CLR 类型（程序集中的类型）</summary>
		public Type ClrType { get; set; }

		/// <summary>脚本中书写的类型名（例如项目自身的 Order）</summary>
		public string TypeName { get; set; }

		/// <summary>元素类型名（例如 List&lt;Order&gt; 中的 Order）</summary>
		public string ElementTypeName { get; set; }

		/// <summary>
		/// <para>是否表示类型本身（而不是类型的实例）</para>
		/// <para>为 true 时成员按静态成员处理，例如 System.Text.StringBuilder</para>
		/// </summary>
		public bool IsStatic { get; set; }

		/// <summary>
		/// 按脚本中书写的类型名创建引用
		/// </summary>
		/// <param name="typeName">类型名，例如 Order、List&lt;Order&gt;</param>
		public static ScriptTypeReference FromTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return null;
			return new ScriptTypeReference
			{
				ClrType = ScriptTypeResolver.Resolve(typeName),
				TypeName = typeName,
				ElementTypeName = ScriptTypeResolver.GetElementTypeName(typeName),
			};
		}

		/// <summary>是否可以提供成员</summary>
		public bool HasMembers
		{
			get { return ClrType != null || !string.IsNullOrEmpty(TypeName); }
		}
	}

	/// <summary>
	/// <para>表达式解析器</para>
	/// <para>把脚本中的表达式（变量、lambda 参数、foreach 循环变量、方法链）解析为类型，</para>
	/// <para>悬停提示与智能补全共用这一份解析结果，保证两者给出的成员一致</para>
	/// </summary>
	public static class ScriptExpressionResolver
	{
		/// <summary>
		/// <para>解析表达式的类型</para>
		/// <para>支持：变量（局部变量、lambda 参数、foreach 循环变量）、</para>
		/// <para>类型（DateTime、System.Text.StringBuilder）、</para>
		/// <para>方法链（orders.OrderByDescending(a => a.Created).ToList()）</para>
		/// </summary>
		/// <param name="document">模板文档（用于查找扩展方法所在的命名空间）</param>
		/// <param name="variables">可见的变量</param>
		/// <param name="expression">表达式</param>
		/// <param name="namespaces">可见的命名空间，为 null 时按文档计算</param>
		/// <returns>解析失败返回 null</returns>
		public static ScriptTypeReference Resolve(TemplateDocument document, IList<ScriptVariable> variables,
			string expression, IEnumerable<string> namespaces)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			string text = expression.Trim();
			if (text.Length == 0) return null;

			int i = 0;
			while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
			int start = i;
			while (i < text.Length && IsIdentifierChar(text[i])) i++;
			string baseName = text.Substring(start, i - start);
			if (baseName.Length == 0) return null;

			ScriptTypeReference current = null;
			bool staticAccess = false;
			ScriptVariable baseVariable = null;

			// 变量优先于类型：变量名可能与类型名相似
			bool foundVariable = false;
			if (variables != null)
			{
				foreach (ScriptVariable variable in variables)
				{
					if (!string.Equals(variable.Name, baseName, StringComparison.Ordinal)) continue;
					foundVariable = true;
					baseVariable = variable;
					current = ScriptTypeReference.FromTypeName(variable.TypeName);
					break;
				}
			}
			if (foundVariable)
			{
				// 变量的类型暂时解析不出来时没有成员可补全
				if (current == null) return null;
			}
			else
			{
				// 整个表达式就是一个类型名（例如 System.Text.StringBuilder）
				if (text.IndexOf('(') < 0)
				{
					Type wholeType = ScriptTypeResolver.Resolve(text);
					if (wholeType != null)
					{
						return new ScriptTypeReference
						{
							ClrType = wholeType,
							TypeName = ScriptTypeResolver.GetWrittenTypeName(wholeType),
							IsStatic = true,
						};
					}
				}

				Type baseType = ScriptTypeResolver.Resolve(baseName);
				if (baseType == null) return null;
				current = new ScriptTypeReference { ClrType = baseType, TypeName = baseType.Name, IsStatic = true };
				staticAccess = true;
			}

			while (i < text.Length)
			{
				while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
				if (i >= text.Length || text[i] != '.') break;
				i++;
				while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
				int memberStart = i;
				while (i < text.Length && IsIdentifierChar(text[i])) i++;
				string memberName = text.Substring(memberStart, i - memberStart);
				if (memberName.Length == 0) return null;

				// 跳过调用的参数
				while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
				if (i < text.Length && text[i] == '(')
				{
					int depth = 0;
					while (i < text.Length)
					{
						if (text[i] == '(') depth++;
						else if (text[i] == ')')
						{
							depth--;
							if (depth == 0)
							{
								i++;
								break;
							}
						}
						i++;
					}
				}

				// 限定符是匿名类型的变量时（@context user = new { Name = "John" }）：
				// 成员的类型从匿名类型的定义中取
				ScriptTypeReference anonymousMember = ResolveAnonymousMemberType(baseVariable, current, memberName);
				if (anonymousMember != null)
				{
					current = anonymousMember;
					staticAccess = false;
					continue;
				}

				current = ResolveMemberType(document, current, memberName, staticAccess, namespaces);
				if (current == null) return null;
				staticAccess = false;
			}
			return current;
		}

		/// <summary>
		/// <para>取匿名类型成员的类型</para>
		/// <para>变量的类型是匿名类型时（例如 @context user = new { Name = "John" }），</para>
		/// <para>成员的类型从变量自己的匿名类型定义中取</para>
		/// </summary>
		/// <param name="variable">限定符的变量</param>
		/// <param name="owner">限定符的类型</param>
		/// <param name="memberName">成员名</param>
		private static ScriptTypeReference ResolveAnonymousMemberType(ScriptVariable variable,
			ScriptTypeReference owner, string memberName)
		{
			if (variable == null || owner == null) return null;
			if (owner.ClrType != null) return null;
			if (!ScriptAnonymousTypes.IsAnonymousName(owner.TypeName)) return null;
			if (string.IsNullOrEmpty(variable.TypeDescription)) return null;

			List<KeyValuePair<string, string>> properties =
				TemplateAnonymousType.ParseDescriptionProperties(variable.TypeDescription, owner.TypeName);
			if (properties == null) return null;
			foreach (KeyValuePair<string, string> property in properties)
			{
				if (!string.Equals(property.Key, memberName, StringComparison.Ordinal)) continue;
				return ScriptTypeReference.FromTypeName(property.Value);
			}
			return null;
		}

		/// <summary>
		/// <para>取成员的类型（方法的返回类型、属性的类型）</para>
		/// <para>项目自身的类型没有 CLR 类型，成员信息来自源代码</para>
		/// </summary>
		private static ScriptTypeReference ResolveMemberType(TemplateDocument document, ScriptTypeReference owner,
			string memberName, bool staticAccess, IEnumerable<string> namespaces)
		{
			if (owner == null) return null;

			if (owner.ClrType != null)
			{
				var members = staticAccess
					? ScriptTypeResolver.GetStaticMembers(owner.ClrType)
					: ScriptTypeResolver.GetInstanceMembers(owner.ClrType);
				foreach (MemberInfoEntry member in members)
				{
					if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
					return new ScriptTypeReference
					{
						ClrType = member.Type,
						TypeName = ScriptTypeResolver.GetWrittenTypeName(member.Type),
						ElementTypeName = owner.ElementTypeName,
					};
				}

				// 扩展方法（例如 ToList、OrderByDescending）
				if (namespaces == null) namespaces = TemplateUsingResolver.GetVisibleNamespaces(document);
				MemberInfoEntry extension = ScriptTypeResolver.FindExtensionMethod(
					ScriptTypeResolver.GetExtensionMethods(owner.ClrType, namespaces, owner.ElementTypeName),
					memberName, owner.ClrType);
				if (extension != null)
				{
					return new ScriptTypeReference
					{
						ClrType = extension.Type,
						// 元素是匿名类型时保留书写的名字（例如 List<'a>）
						TypeName = extension.TypeName ?? ScriptTypeResolver.GetWrittenTypeName(extension.Type),
						ElementTypeName = owner.ElementTypeName,
					};
				}
				return null;
			}

			// 项目自身的类型：成员信息来自源代码
			foreach (SourceMemberInfo member in TemplateProjectInfo.GetSourceMembers(owner.TypeName))
			{
				if (!string.Equals(member.Name, memberName, StringComparison.Ordinal)) continue;
				return new ScriptTypeReference
				{
					ClrType = ScriptTypeResolver.Resolve(member.TypeName),
					TypeName = member.TypeName,
					ElementTypeName = ScriptTypeResolver.GetElementTypeName(member.TypeName),
				};
			}
			return null;
		}

		/// <summary>
		/// <para>取某个类型中成员的类型</para>
		/// <para>类型可以是程序集中的类型，也可以是项目自身的类型；</para>
		/// <para>限定符不是变量时（例如 LINQ 查询的范围变量）用这个方法解析成员</para>
		/// </summary>
		/// <param name="document">模板文档</param>
		/// <param name="typeName">限定符的类型名</param>
		/// <param name="memberName">成员名</param>
		/// <returns>解析失败返回 null</returns>
		public static ScriptTypeReference GetMemberType(TemplateDocument document, string typeName,
			string memberName)
		{
			if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(memberName)) return null;
			ScriptTypeReference owner = ScriptTypeReference.FromTypeName(typeName);
			if (owner == null) return null;
			return ResolveMemberType(document, owner, memberName, false, null);
		}

		/// <summary>
		/// <para>取点号前面的完整表达式</para>
		/// <para>包含方法调用，例如 orders.OrderByDescending(a =&gt; a.Created).ToList</para>
		/// </summary>
		/// <param name="text">脚本文本</param>
		/// <param name="dot">点号的位置</param>
		/// <param name="limit">表达式开始的位置下限</param>
		public static string GetQualifierExpression(string text, int dot, int limit)
		{
			if (string.IsNullOrEmpty(text) || dot < 0) return null;

			int i = dot - 1;
			while (i >= limit && char.IsWhiteSpace(text[i])) i--;
			if (i < limit) return null;
			int end = i + 1;

			int depth = 0;
			while (i >= limit)
			{
				char c = text[i];
				if (c == ')' || c == ']')
				{
					depth++;
					i--;
					continue;
				}
				if (c == '(' || c == '[')
				{
					if (depth == 0) break;
					depth--;
					i--;
					continue;
				}
				// 括号之外的表达式只能由标识符、点号组成
				if (depth == 0 && !IsIdentifierChar(c) && c != '.') break;
				i--;
			}
			int start = i + 1;
			string expression = text.Substring(start, end - start).Trim();
			return expression.Length == 0 ? null : expression;
		}

		/// <summary>
		/// <para>取表达式中由标识符与点号组成的名称链</para>
		/// <para>用于判断限定符是不是命名空间；方法调用之前的部分会被截断</para>
		/// </summary>
		/// <param name="expression">表达式</param>
		public static string GetNameChain(string expression)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			string text = expression.Trim();
			int call = text.IndexOf('(');
			if (call >= 0) text = text.Substring(0, call);
			text = text.Trim().Trim('.').Trim();
			return text.Length == 0 ? null : text;
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
