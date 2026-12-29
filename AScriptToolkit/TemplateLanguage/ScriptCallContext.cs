using System;
using System.Collections.Generic;
using System.Reflection;

namespace AScriptToolkit.TemplateLanguage
{
	/// <summary>
	/// <para>光标所在的方法调用</para>
	/// <para>用于判断参数的类型是不是委托（Delegate）：</para>
	/// <para>调用方法时如果参数是委托类型，通常会写 lambda 表达式，</para>
	/// <para>此时不能默认选中补全项，也不能把补全项上屏覆盖用户自己写的参数名</para>
	/// </summary>
	public sealed class ScriptCallContext
	{
		/// <summary>接收者（点号之前的表达式），例如 orders</summary>
		public string Receiver { get; set; }

		/// <summary>方法名，例如 Where</summary>
		public string MethodName { get; set; }

		/// <summary>光标所在的参数序号（从 0 开始）</summary>
		public int ArgumentIndex { get; set; }

		/// <summary>这次调用的参数个数</summary>
		public int ArgumentCount { get; set; }

		/// <summary>光标所在参数的类型（解析不出来时为 null）</summary>
		public Type ParameterType { get; set; }

		/// <summary>光标所在的参数是不是委托类型</summary>
		public bool IsDelegateArgument
		{
			get { return ParameterType != null && typeof(Delegate).IsAssignableFrom(ParameterType); }
		}

		/// <summary>委托的参数类型（例如 Func&lt;Order, bool&gt; 得到 Order）</summary>
		public Type[] DelegateParameterTypes { get; set; }

		/// <summary>委托的参数类型名（例如 Order），用于推断 lambda 参数的类型</summary>
		public string[] DelegateParameterTypeNames { get; set; }

		/// <summary>
		/// <para>参数中 lambda 箭头（=&gt;）的起始位置（没有箭头时为 -1）</para>
		/// <para>箭头之前是 lambda 的参数部分，箭头之后是 lambda 的表达式部分</para>
		/// </summary>
		public int LambdaArrowStart { get; set; } = -1;

		/// <summary>
		/// lambda 箭头（=&gt;）的结束位置（不包含，没有箭头时为 -1）
		/// </summary>
		public int LambdaArrowEnd { get; set; } = -1;
	}

	/// <summary>
	/// <para>分析光标所在的方法调用</para>
	/// <para>找出调用语句的方法名、接收者以及光标所在的参数，</para>
	/// <para>再解析出这个参数的类型，从而判断它是不是委托类型</para>
	/// </summary>
	public static class ScriptCallAnalyzer
	{
		/// <summary>
		/// <para>分析脚本中指定位置所在的调用</para>
		/// <para>位置之前最近的一个没有闭合的左括号就是这次调用的参数列表</para>
		/// </summary>
		/// <param name="scriptText">脚本内容</param>
		/// <param name="caret">光标在脚本内容中的位置</param>
		/// <param name="variables">可见的变量（用于解析接收者的类型）</param>
		/// <param name="namespaces">可见的命名空间（用于查找扩展方法）</param>
		public static ScriptCallContext Analyze(string scriptText, int caret, List<ScriptVariable> variables,
			IEnumerable<string> namespaces)
		{
			var context = new ScriptCallContext();
			if (string.IsNullOrEmpty(scriptText)) return context;
			if (caret < 0) caret = 0;
			if (caret > scriptText.Length) caret = scriptText.Length;

			string masked = ScriptLexer.MaskStringsAndComments(scriptText);

			int open = FindEnclosingOpenParen(masked, caret);
			if (open < 0) return context;

			context.ArgumentIndex = CountArgumentIndex(masked, open, caret);
			context.ArgumentCount = CountArguments(masked, open);
			FindLambdaArrow(masked, open, caret, context);

			// 方法名：左括号之前的标识符
			int nameEnd = open - 1;
			while (nameEnd >= 0 && char.IsWhiteSpace(masked[nameEnd])) nameEnd--;
			int nameStart = nameEnd;
			while (nameStart >= 0 && IsIdentifierChar(masked[nameStart])) nameStart--;
			nameStart++;
			if (nameStart > nameEnd) return context;
			context.MethodName = masked.Substring(nameStart, nameEnd - nameStart + 1);

			// 接收者：方法名之前的点号
			int i = nameStart - 1;
			while (i >= 0 && char.IsWhiteSpace(masked[i])) i--;
			if (i < 0 || masked[i] != '.') return context;
			int chainEnd = i;
			int chainStart = i;
			while (chainStart > 0 && (IsIdentifierChar(masked[chainStart - 1]) || masked[chainStart - 1] == '.'))
			{
				chainStart--;
			}
			context.Receiver = masked.Substring(chainStart, chainEnd - chainStart);

			ResolveParameterType(context, variables, namespaces);
			return context;
		}

		/// <summary>
		/// <para>解析光标所在参数的类型</para>
		/// <para>先找接收者类型上的方法，找不到时再找扩展方法</para>
		/// </summary>
		private static void ResolveParameterType(ScriptCallContext context, List<ScriptVariable> variables,
			IEnumerable<string> namespaces)
		{
			Type receiverType = ResolveReceiverType(context.Receiver, variables);
			if (receiverType == null) return;

			MethodInfo method = FindMethod(receiverType, context.MethodName, context.ArgumentIndex,
				context.ArgumentCount, namespaces, out bool isExtensionMethod);
			if (method == null) return;

			ParameterInfo[] parameters = method.GetParameters();
			// 扩展方法的第一个参数是接收者，参数序号要往后挪一个
			int index = context.ArgumentIndex + (isExtensionMethod ? 1 : 0);
			if (index < 0 || index >= parameters.Length) return;

			Type parameterType = parameters[index].ParameterType;
			context.ParameterType = parameterType;
			if (!typeof(Delegate).IsAssignableFrom(parameterType)) return;

			MethodInfo invoke = parameterType.GetMethod("Invoke");
			if (invoke == null) return;
			ParameterInfo[] invokeParameters = invoke.GetParameters();
			var types = new Type[invokeParameters.Length];
			var names = new string[invokeParameters.Length];
			for (int i = 0; i < invokeParameters.Length; i++)
			{
				types[i] = invokeParameters[i].ParameterType;
				names[i] = GetWrittenTypeName(types[i]);
			}
			context.DelegateParameterTypes = types;
			context.DelegateParameterTypeNames = names;
		}

		/// <summary>
		/// <para>查找方法</para>
		/// <para>参数个数与实际调用一致的重载优先，其次是参数类型为委托的重载</para>
		/// </summary>
		private static MethodInfo FindMethod(Type receiverType, string methodName, int argumentIndex,
			int argumentCount, IEnumerable<string> namespaces, out bool isExtensionMethod)
		{
			isExtensionMethod = false;
			if (receiverType == null || string.IsNullOrEmpty(methodName)) return null;

			MethodInfo best = null;
			int bestScore = int.MinValue;

			foreach (MethodInfo method in receiverType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
			{
				if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)) continue;
				int score = Score(method, argumentIndex, argumentCount, false);
				if (score <= int.MinValue) continue;
				if (score > bestScore)
				{
					bestScore = score;
					best = method;
					isExtensionMethod = false;
				}
			}

			if (namespaces != null)
			{
				// 扩展方法：参数个数相同的重载中，与目标类型最匹配的优先
				// （当前类型 → 当前实现的接口 → 父类型 → 父接口）
				MethodInfo bestExtension = null;
				int bestExtensionScore = int.MinValue;
				int bestExtensionMatch = int.MaxValue;
				foreach (MethodInfo method in ScriptTypeResolver.GetApplicableExtensionMethods(receiverType, namespaces))
				{
					if (!string.Equals(method.Name, methodName, StringComparison.Ordinal)) continue;
					int score = Score(method, argumentIndex, argumentCount, true);
					if (score <= int.MinValue) continue;
					int match = ScriptTypeResolver.GetMethodMatchScore(method, receiverType);
					if (score > bestExtensionScore
						|| (score == bestExtensionScore && match < bestExtensionMatch))
					{
						bestExtensionScore = score;
						bestExtensionMatch = match;
						bestExtension = method;
					}
				}
				if (bestExtension != null && bestExtensionScore > bestScore)
				{
					bestScore = bestExtensionScore;
					best = bestExtension;
					isExtensionMethod = true;
				}
			}

			return best;
		}

		/// <summary>
		/// <para>给重载打分</para>
		/// <para>参数个数与实际调用一致的重载最合适，其次是该参数为委托类型的重载</para>
		/// </summary>
		private static int Score(MethodInfo method, int argumentIndex, int argumentCount, bool isExtensionMethod)
		{
			ParameterInfo[] parameters = method.GetParameters();
			int index = argumentIndex + (isExtensionMethod ? 1 : 0);
			if (index < 0 || index >= parameters.Length) return int.MinValue;

			int score = 0;
			if (parameters.Length == argumentCount) score += 4;
			else if (parameters.Length == argumentCount - 1) score += 1;
			if (typeof(Delegate).IsAssignableFrom(parameters[index].ParameterType)) score += 2;
			return score;
		}

		/// <summary>
		/// <para>解析接收者的类型</para>
		/// <para>只处理单个标识符（例如 orders），方法链的接收者暂时无法解析</para>
		/// </summary>
		private static Type ResolveReceiverType(string receiver, List<ScriptVariable> variables)
		{
			if (string.IsNullOrEmpty(receiver)) return null;
			if (receiver.IndexOf('.') >= 0) return null;
			if (variables == null) return null;

			string typeName = null;
			foreach (ScriptVariable variable in variables)
			{
				if (!string.Equals(variable.Name, receiver, StringComparison.Ordinal)) continue;
				typeName = variable.TypeName;
				break;
			}
			if (string.IsNullOrEmpty(typeName)) return null;
			return ScriptTypeResolver.Resolve(typeName);
		}

		/// <summary>
		/// <para>找出光标之前最近的一个没有闭合的左括号</para>
		/// <para>找不到时返回 -1</para>
		/// </summary>
		private static int FindEnclosingOpenParen(string masked, int caret)
		{
			var stack = new List<int>();
			for (int i = 0; i < caret; i++)
			{
				char c = masked[i];
				if (c == '(') stack.Add(i);
				else if (c == ')')
				{
					if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
				}
			}
			if (stack.Count == 0) return -1;
			return stack[stack.Count - 1];
		}

		/// <summary>
		/// <para>找出参数中的 lambda 箭头（=&gt;）</para>
		/// <para>箭头之前是 lambda 的参数部分（x），箭头之后是表达式部分（x =&gt; x.Name）</para>
		/// <para>箭头必须在光标之前、并且与光标在同一个参数中</para>
		/// </summary>
		/// <param name="masked">去掉字符串与注释的脚本内容</param>
		/// <param name="open">参数列表的左括号位置</param>
		/// <param name="caret">光标在脚本内容中的位置</param>
		/// <param name="context">分析结果</param>
		private static void FindLambdaArrow(string masked, int open, int caret, ScriptCallContext context)
		{
			int depth = 0;
			int arrowStart = -1;
			int arrowEnd = -1;
			for (int i = open + 1; i < caret; i++)
			{
				char c = masked[i];
				if (c == '(' || c == '[' || c == '{')
				{
					depth++;
					continue;
				}
				if (c == ')' || c == ']' || c == '}')
				{
					depth--;
					continue;
				}
				if (depth != 0) continue;
				// 逗号之后是下一个参数，之前找到的箭头不在光标所在的参数中
				if (c == ',')
				{
					arrowStart = -1;
					arrowEnd = -1;
					continue;
				}
				// 箭头：= 之后紧跟着 >
				if (c == '=' && i + 1 < caret && masked[i + 1] == '>')
				{
					arrowStart = i;
					arrowEnd = i + 2;
				}
			}
			context.LambdaArrowStart = arrowStart;
			context.LambdaArrowEnd = arrowEnd;
		}

		/// <summary>
		/// <para>光标所在的参数序号</para>
		/// <para>这一层括号中、光标之前的逗号个数就是参数序号</para>
		/// </summary>
		private static int CountArgumentIndex(string masked, int open, int caret)
		{
			int depth = 0;
			int index = 0;
			for (int i = open + 1; i < caret; i++)
			{
				char c = masked[i];
				if (c == '(' || c == '[' || c == '{') depth++;
				else if (c == ')' || c == ']' || c == '}') depth--;
				else if (c == ',' && depth == 0) index++;
			}
			return index;
		}

		/// <summary>
		/// <para>这次调用的参数个数</para>
		/// <para>调用还没有写完时，按已有的参数个数计算</para>
		/// </summary>
		private static int CountArguments(string masked, int open)
		{
			int depth = 0;
			int count = 1;
			for (int i = open + 1; i < masked.Length; i++)
			{
				char c = masked[i];
				if (c == '(' || c == '[' || c == '{') depth++;
				else if (c == ')' || c == ']' || c == '}')
				{
					if (depth == 0) return count;
					depth--;
				}
				else if (c == ',' && depth == 0) count++;
			}
			return count;
		}

		/// <summary>
		/// <para>取类型在脚本中书写的名字</para>
		/// <para>例如 List&lt;Order&gt; 得到 List&lt;Order&gt;，Order 得到 Order</para>
		/// </summary>
		public static string GetWrittenTypeName(Type type)
		{
			return ScriptTypeResolver.GetWrittenTypeName(type);
		}

		private static bool IsIdentifierChar(char c)
		{
			return char.IsLetterOrDigit(c) || c == '_';
		}
	}
}
