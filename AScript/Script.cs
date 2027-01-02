using AScript.Lang.CSharp;
using AScript.Nodes;
using AScript.Readers;
using System;
using System.IO;
using System.Linq.Expressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AScript
{
	/// <summary>
	/// 脚本执行（非线程安全）
	/// </summary>
	public class Script
	{
		/// <summary>
		/// 脚本语言列表
		/// </summary>
		public static readonly ScriptLangCollection Langs = new ScriptLangCollection();

		/// <summary>
		/// 默认词法分析器
		/// </summary>
		public static ILexicalAnalyzer DefaultLexicalAnalyzer = Lexicals.DefaultLexicalAnalyzer.Instance;
		/// <summary>
		/// 默认语法分析器
		/// </summary>
		public static ISyntaxAnalyzer DefaultSyntaxAnalyzer = Syntaxs.DefaultSyntaxAnalyzer.Instance;

		/// <summary>
		/// 默认编译选项
		/// </summary>
		public static readonly BuildOptions DefaultOptions = new BuildOptions { ThrowIfVariableNotExists = true };

		/// <summary>
		/// 缓存
		/// </summary>
		public static readonly Cache<Delegate> Cache = new Cache<Delegate>();

		/// <summary>
		/// 匿名类型管理
		/// </summary>
		public static readonly AnonymousTypeManager AnonymousTypes = new AnonymousTypeManager();

		/// <summary>
		/// 上下文
		/// </summary>
		public ScriptContext Context { get; set; }

		/// <summary>
		/// 编译选项
		/// </summary>
		public BuildOptions Options { get; private set; } = new BuildOptions(DefaultOptions);

		static Script()
		{
			Langs.Set("CSharp", CSharpLang.Instance, true);
		}

		/// <summary>
		/// 
		/// </summary>
		public Script() : this(new ScriptContext()) { }
		/// <summary>
		/// 
		/// </summary>
		/// <param name="lang"></param>
		public Script(object lang) : this(new ScriptContext { Lang = lang }) { }
		/// <summary>
		/// 
		/// </summary>
		/// <param name="context"></param>
		public Script(ScriptContext context)
		{
			this.Context = context;
		}

		/// <summary>
		/// <para>转换执行字符串中的表达式</para>
		/// <para>使用${}包含的脚本块，执行结果会拼接到字符串对应位置</para>
		/// <para>使用@{}包含的脚本块只执行，不输出结果</para>
		/// <para>使用@* *@包含的注释块被跳过，不输出</para>
		/// <para>脚本块和注释块独占一行时（前后没有空白字符和其他内容），移除该行的换行符</para>
		/// <para>文本中可以使用\转义\、@、$这三个字符</para>
		/// <para>例如"Hello ${name}, today is ${DateTime.Now.ToString('yyyy-MM-dd')}"</para>
		/// </summary>
		/// <param name="s"></param>
		/// <returns></returns>
		public string Translate(string s)
		{
			return Translate(s, this.Options.CompileMode ?? ECompileMode.None);
		}

		/// <summary>
		/// <para>转换执行字符串中的表达式</para>
		/// <para>使用${}包含的脚本块，执行结果会拼接到字符串对应位置</para>
		/// <para>使用@{}包含的脚本块只执行，不输出结果</para>
		/// <para>使用@* *@包含的注释块被跳过，不输出</para>
		/// <para>脚本块和注释块独占一行时（前后没有空白字符和其他内容），移除该行的换行符</para>
		/// <para>文本中可以使用\转义\、@、$这三个字符</para>
		/// <para>例如"Hello ${name}, today is ${DateTime.Now.ToString('yyyy-MM-dd')}"</para>
		/// </summary>
		/// <param name="s"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public string Translate(string s, ECompileMode compileMode)
		{
			if (string.IsNullOrEmpty(s)) return s;
			bool translated = false;
			int index = 0;
			var sb = new StringBuilder(s.Length);
			var options = (this.Options.CompileMode ?? ECompileMode.None) == compileMode ? this.Options : new BuildOptions(this.Options) { CompileMode = compileMode };
			var context = new ScriptContext(this.Context);
			context.SetVar("output", sb);
			context.AddAction<StringBuilder, object>("Write", (o, v) => o.Append(v));
			context.AddAction<StringBuilder>("WriteLine", (o) => o.AppendLine());
			context.AddAction<StringBuilder, object>("WriteLine", (o, v) => o.AppendLine(v?.ToString()));
			while (index < s.Length)
			{
				var c = s[index];
				// 转义字符，\可以转义\、@、$这三个字符
				if (c == '\\' && index + 1 < s.Length && IsEscapeChar(s[index + 1]))
				{
					translated = true;
					sb.Append(s[index + 1]);
					index += 2;
					continue;
				}
				if (c == '$' || c == '@')
				{
					int nextIndex = index + 1;
					if (nextIndex < s.Length)
					{
						if (s[nextIndex] == '{')
						{
							// 执行脚本
							translated = true;
							// 块的起始位置（用于判断块是否独占一行）
							int blockStart = index;
							var tokenStream = GetTokenStream(this.Context, s, nextIndex + 1);
							var translateTokenStream = new TranslateTokenStream(tokenStream);
							var analyzer = GetSyntaxAnalyzer(this.Context);
							if (compileMode == ECompileMode.All)
							{
								var buildContext = new BuildContext();
								var node = analyzer.Build(buildContext, context, options, new TokenReader(translateTokenStream, false));
								var body = node.Build(buildContext, context, options);
								PoolManage.Return(node);
								var bodys = body == null ? null : new[] { body };
								var lambda = buildContext.Build(context, options, bodys);
								var del = lambda.Compile();
								var result = del.DynamicInvoke(context);
								if (c == '$') sb.Append(result);
							}
							else
							{
								var result = analyzer.Eval(context, options, translateTokenStream, out _);
								if (c == '$') sb.Append(result);
							}
							index = ((StringCharStream)((DefaultTokenStream)tokenStream).CharReader.Stream).CurrentIndex;
							if (c == '@')
							{
								// 脚本块独占一行时，移除该行的换行符
								RemoveScriptLine(s, blockStart, ref index);
							}
							continue;
						}
						if (c == '@' && s[nextIndex] == '*')
						{
							// 注释块@*...*@，注释内容不输出
							translated = true;
							// 块的起始位置（用于判断块是否独占一行）
							int blockStart = index;
							int endIndex = s.IndexOf("*@", nextIndex + 1, StringComparison.Ordinal);
							if (endIndex < 0)
							{
								throw new Exceptions.ScriptAnalyzingException(Token.Empty, "注释块未闭合");
							}
							index = endIndex + 2;
							// 注释独占一行时，移除该行的换行符
							RemoveScriptLine(s, blockStart, ref index);
							continue;
						}
					}
				}
				sb.Append(c);
				index++;
			}
			return translated ? sb.ToString() : s;
		}

		/// <summary>
		/// 可转义的字符，只有这三个字符可以用'\'转义
		/// </summary>
		/// <param name="c"></param>
		/// <returns></returns>
		private static bool IsEscapeChar(char c)
		{
			return c == '\\' || c == '@' || c == '$';
		}

		/// <summary>
		/// <para>脚本块（或注释块）独占一行时，移除该行的换行符</para>
		/// <para>独占一行的判断：块之前是行首、块之后是行尾，前后有空白字符或者其他内容都不算独占一行</para>
		/// </summary>
		/// <param name="s">原始字符串</param>
		/// <param name="blockStart">块的起始位置</param>
		/// <param name="index">块之后的位置（引用，移除换行符后会更新）</param>
		private static void RemoveScriptLine(string s, int blockStart, ref int index)
		{
			// 块之前必须是行首
			if (blockStart > 0 && s[blockStart - 1] != '\r' && s[blockStart - 1] != '\n') return;
			// 块之后必须是行尾
			if (index < s.Length && s[index] != '\r' && s[index] != '\n') return;
			// 移除换行符
			if (index < s.Length)
			{
				if (s[index] == '\r')
				{
					index++;
					if (index < s.Length && s[index] == '\n') index++;
				}
				else
				{
					index++;
				}
			}
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression">脚本</param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<EvalResult> EvalAsync(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			return EvalAsync(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion, cancellationToken);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(string expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(null, this.Context, this.Options, expression, out returnType, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public T Eval<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (string.IsNullOrEmpty(expression)) return default;

			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = Compile<T>(expression, cacheTime, cacheKey, cacheVersion);
				//return func();

				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone)
				{
					if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, expression);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = Eval(this.Context, this.Options, expression, out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression)) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				//return func();

				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone)
				{
					if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = (await EvalAsync(this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(expression, out _, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<EvalResult> EvalAsync(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L)
			{
				return default;
			}
			if (cacheTime != 0 && !string.IsNullOrEmpty(cacheKey)
				|| (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				var value = (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
				return new EvalResult(value, func.Method.ReturnType);
			}
			return await EvalAsync(this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Stream expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(null, this.Context, this.Options, expression, out returnType, cacheTime, cacheKey, cacheVersion);
			//if (expression == null || expression.Length == 0L)
			//{
			//	returnType = null;
			//	return null;
			//}
			//bool standalone = this.Options.Standalone ?? false;
			//if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey)
			//	|| (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			//{
			//	var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			//	returnType = func.Method.ReturnType;
			//	return standalone ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			//}
			//return Eval(this.Context, this.Options, expression, out returnType);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public T Eval<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null || expression.Length == 0L) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = Compile<T>(expression, cacheTime, cacheKey, cacheVersion);
				//return func();

				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
				{
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, expression);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0 && !string.IsNullOrEmpty(cacheKey))
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = Eval(this.Context, this.Options, expression, out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				//return func();

				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
				{
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0 && !string.IsNullOrEmpty(cacheKey))
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = (await EvalAsync(this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(expression, out _, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Func<string> expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null)
			{
				returnType = null;
				return null;
			}
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
				returnType = func.Method.ReturnType;
				return standalone ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			}
			return Eval(this.Context, this.Options, expression(), out returnType);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<EvalResult> EvalAsync(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				var value = (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
				return new EvalResult(value, func.Method.ReturnType);
			}
			return await EvalAsync(this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public T Eval<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = Compile<T>(expression, cacheTime, cacheKey, cacheVersion);
				//return func();
				string s = null;
				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone)
				{
					if (string.IsNullOrEmpty(cacheKey))
					{
						s = expression();
						if (string.IsNullOrEmpty(s)) return default;
						cacheKey = s;
					}
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, s ?? expression());
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = Eval(this.Context, this.Options, expression(), out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null)
			{
				return default;
			}
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				//return func();
				string s = null;
				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone)
				{
					if (string.IsNullOrEmpty(cacheKey))
					{
						s = expression();
						if (string.IsNullOrEmpty(s)) return default;
						cacheKey = s;
					}
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, s ?? expression(), cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = (await EvalAsync(this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(expression, out _, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object Eval(Func<Stream> expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null)
			{
				returnType = null;
				return null;
			}
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey)
				|| (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
				returnType = func.Method.ReturnType;
				return standalone ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			}
			return Eval(this.Context, this.Options, expression(), out returnType);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<EvalResult> EvalAsync(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				var value = (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
				return new EvalResult(value, func.Method.ReturnType);
			}
			return await EvalAsync(this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public T Eval<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = Compile<T>(expression, cacheTime, cacheKey, cacheVersion);
				//return func();
				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
				{
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, expression());
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = Eval(this.Context, this.Options, expression(), out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null) return default;
			if (cacheTime != 0 || (this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				//return func();
				bool standalone = this.Options.Standalone ?? false;
				if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
				{
					if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
					{
						return ((Func<ScriptContext, T>)d)(this.Context);
					}
				}

				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (standalone) return ((Func<T>)func)();

				if (cacheTime != 0)
				{
					Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
				}

				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = (await EvalAsync(this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public object Eval(string expression, ECompileMode compileMode)
		{
			return Eval(expression, out _, compileMode);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public object Eval(string expression, out Type returnType, ECompileMode compileMode)
		{
			if (string.IsNullOrEmpty(expression))
			{
				returnType = null;
				return null;
			}
			if (compileMode == ECompileMode.All)
			{
				//var func = CompileGlobal(expression);
				var func = Compile(null, this.Context, this.Options, expression);
				returnType = func.Method.ReturnType;
				return (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			return Eval(this.Context, options, expression, out returnType);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<EvalResult> EvalAsync(string expression, ECompileMode compileMode, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression))
			{
				return default;
			}
			if (compileMode == ECompileMode.All)
			{
				var func = await CompileGlobalAsync(expression, cancellationToken: cancellationToken).ConfigureAwait(false);
				var value = (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
				return new EvalResult(value, func.Method.ReturnType);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			return await EvalAsync(this.Context, options, expression, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public T Eval<T>(string expression, ECompileMode compileMode)
		{
			if (string.IsNullOrEmpty(expression)) return default;

			if (compileMode == ECompileMode.All)
			{
				//var func = Compile<T>(expression);
				//return func();
				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, expression);
				if (func == null) return default;
				if (this.Options.Standalone ?? false) return ((Func<T>)func)();
				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			var value = Eval(this.Context, options, expression, out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(string expression, ECompileMode compileMode, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression))
			{
				return default;
			}
			if (compileMode == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cancellationToken: cancellationToken).ConfigureAwait(false);
				//return func();
				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (this.Options.Standalone ?? false) return ((Func<T>)func)();
				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			var value = (await EvalAsync(this.Context, options, expression, cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public object Eval(Stream expression, ECompileMode compileMode)
		{
			return Eval(expression, out _, compileMode);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public object Eval(Stream expression, out Type returnType, ECompileMode compileMode)
		{
			if (expression == null || expression.Length == 0L)
			{
				returnType = null;
				return null;
			}
			if (compileMode == ECompileMode.All)
			{
				//var func = CompileGlobal(expression);
				var func = Compile(null, this.Context, this.Options, expression);
				returnType = func.Method.ReturnType;
				return (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			return Eval(this.Context, options, expression, out returnType);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<EvalResult> EvalAsync(Stream expression, ECompileMode compileMode, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L)
			{
				return default;
			}
			if (compileMode == ECompileMode.All)
			{
				var func = await CompileGlobalAsync(expression, cancellationToken: cancellationToken).ConfigureAwait(false);
				var value = (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
				return new EvalResult(value, func.Method.ReturnType);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			return await EvalAsync(this.Context, options, expression, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public T Eval<T>(Stream expression, ECompileMode compileMode)
		{
			if (expression == null || expression.Length == 0L)
			{
				return default;
			}
			if (compileMode == ECompileMode.All)
			{
				//var func = Compile<T>(expression);
				//return func();
				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, expression);
				if (func == null) return default;
				if (this.Options.Standalone ?? false) return ((Func<T>)func)();
				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			var value = Eval(this.Context, options, expression, out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 异步计算表达式，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="compileMode"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<T> EvalAsync<T>(Stream expression, ECompileMode compileMode, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L)
			{
				return default;
			}
			if (compileMode == ECompileMode.All)
			{
				//var func = await CompileAsync<T>(expression, cancellationToken: cancellationToken).ConfigureAwait(false);
				//return func();
				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
				if (func == null) return default;
				if (this.Options.Standalone ?? false) return ((Func<T>)func)();
				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var options = new BuildOptions(this.Options) { CompileMode = compileMode };
			var value = (await EvalAsync(this.Context, options, expression, cancellationToken).ConfigureAwait(false)).Value;
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式树，返回结果
		/// </summary>
		/// <param name="node"></param>
		/// <returns></returns>
		public object Eval(ITreeNode node)
		{
			return Eval(node, out _);
		}

		/// <summary>
		/// 计算表达式树，返回结果和类型
		/// </summary>
		/// <param name="node"></param>
		/// <param name="returnType"></param>
		/// <returns></returns>
		public object Eval(ITreeNode node, out Type returnType)
		{
			if (node == null)
			{
				returnType = null;
				return null;
			}
			if ((this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = CompileGlobal(node);
				var func = Compile(null, this.Context, this.Options, node);
				returnType = func.Method.ReturnType;
				return (this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context);
			}
			return node.Eval(this.Context, this.Options, new EvalControl(), out returnType);
		}

		/// <summary>
		/// 计算表达式树，返回结果
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="node"></param>
		/// <returns></returns>
		public T Eval<T>(ITreeNode node)
		{
			if (node == null) return default;
			if ((this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				//var func = Compile<T>(node);
				//return func();
				var buildContext = new BuildContext { ReturnType = typeof(T) };
				var func = Compile(buildContext, this.Context, this.Options, node);
				if (func == null) return default;
				if (this.Options.Standalone ?? false) return ((Func<T>)func)();
				return ((Func<ScriptContext, T>)func)(this.Context);
			}
			var value = node.Eval(this.Context, this.Options, new EvalControl(), out _);
			return ScriptUtils.Convert<T>(value);
		}

		/// <summary>
		/// 计算表达式，返回结果
		/// </summary>
		/// <param name="tokenStream"></param>
		/// <returns></returns>
		public object Eval(ITokenStream tokenStream)
		{
			return Eval(tokenStream, out _);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型
		/// </summary>
		/// <param name="tokenStream"></param>
		/// <param name="returnType"></param>
		/// <returns></returns>
		public object Eval(ITokenStream tokenStream, out Type returnType)
		{
			return Eval(this.Context, this.Options, tokenStream, out returnType);
		}

		/// <summary>
		/// 异步计算表达式，返回结果和类型
		/// </summary>
		/// <param name="tokenStream"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<EvalResult> EvalAsync(ITokenStream tokenStream, CancellationToken cancellationToken = default)
		{
			return EvalAsync(this.Context, this.Options, tokenStream, cancellationToken);
		}

		/// <summary>
		/// 执行文件脚本
		/// </summary>
		/// <param name="filePath">文件路径</param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取文件完整路径）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public object EvalFile(string filePath, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (cacheTime == 0)
			{
				return Eval(System.IO.File.OpenRead(filePath));
			}
			if (string.IsNullOrEmpty(cacheKey))
			{
				cacheKey = Path.GetFullPath(filePath);
			}
			return Eval(() => System.IO.File.OpenRead(filePath), cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 异步执行文件脚本
		/// </summary>
		/// <param name="filePath">文件路径</param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取文件完整路径）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<EvalResult> EvalFileAsync(string filePath, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (cacheTime == 0)
			{
				return EvalAsync(System.IO.File.OpenRead(filePath), cancellationToken: cancellationToken);
			}
			if (string.IsNullOrEmpty(cacheKey))
			{
				cacheKey = Path.GetFullPath(filePath);
			}
			return EvalAsync(() => System.IO.File.OpenRead(filePath), cacheTime, cacheKey, cacheVersion, cancellationToken);
		}

		/// <summary>
		/// 执行文件
		/// </summary>
		/// <param name="filePath"></param>
		/// <param name="compileMode"></param>
		/// <returns></returns>
		public object EvalFile(string filePath, ECompileMode compileMode)
		{
			return Eval(System.IO.File.OpenRead(filePath), compileMode);
		}

		/// <summary>
		/// 异步执行文件
		/// </summary>
		/// <param name="filePath"></param>
		/// <param name="compileMode"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<EvalResult> EvalFileAsync(string filePath, ECompileMode compileMode, CancellationToken cancellationToken = default)
		{
			return EvalAsync(System.IO.File.OpenRead(filePath), compileMode, cancellationToken);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Delegate CompileGlobal(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Compile(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<Delegate> CompileGlobalAsync(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			return CompileAsync(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion, cancellationToken);
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Delegate CompileGlobal(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Compile(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<Delegate> CompileGlobalAsync(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			return CompileAsync(null, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion, cancellationToken);
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Delegate CompileGlobal(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null) return null;

			string s = null;
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey))
				{
					s = expression();
					if (string.IsNullOrEmpty(s)) return null;
					cacheKey = s;
				}
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = Compile(null, this.Context, this.Options, s ?? expression());
			if (func == null) return null;

			if (cacheTime != 0 && !standalone)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Delegate> CompileGlobalAsync(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null) return null;

			string s = null;
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey))
				{
					s = expression();
					if (string.IsNullOrEmpty(s)) return null;
					cacheKey = s;
				}
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = await CompileAsync(null, this.Context, this.Options, s ?? expression(), cancellationToken).ConfigureAwait(false);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Delegate CompileGlobal(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = Compile(null, this.Context, this.Options, expression());
			if (func == null) return null;

			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Delegate> CompileGlobalAsync(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = await CompileAsync(null, this.Context, this.Options, expression(), cancellationToken).ConfigureAwait(false);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="node"></param>
		/// <returns></returns>
		public Delegate CompileGlobal(ITreeNode node)
		{
			if (node == null) return null;
			var buildContext = new BuildContext();
			BuildOptions buildOptions;
			if ((this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = this.Options;
			}
			else
			{
				buildOptions = new BuildOptions(this.Options) { CompileMode = ECompileMode.All };
			}
			var body = node.Build(buildContext, this.Context, buildOptions);
			PoolManage.Return(node);
			return buildContext.Compile(this.Context, buildOptions, body);
		}

		public Delegate CompileGlobal(string expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			int argTypesCount = argTypes == null ? 0 : argTypes.Length;
			int argNamesCount = argNames == null ? 0 : argNames.Length;
			if (argTypesCount != argNamesCount)
			{
				throw new Exceptions.ScriptAnalyzingException(Token.Empty, $"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
			}

			var buildContext = new BuildContext
			{
				ReturnType = returnType
			};
			if (argTypesCount > 0)
			{
				for (int i = 0; i < argTypesCount; i++)
				{
					string name = argNames[i];
					Type type = argTypes[i];
					buildContext.Parameters.Add(name, System.Linq.Expressions.Expression.Parameter(type, name));
				}
			}
			return Compile(buildContext, this.Context, this.Options, expression);
		}

		public Delegate CompileGlobal(Stream expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			if (expression == null) return null;
			int argTypesCount = argTypes == null ? 0 : argTypes.Length;
			int argNamesCount = argNames == null ? 0 : argNames.Length;
			if (argTypesCount != argNamesCount)
			{
				throw new Exceptions.ScriptAnalyzingException(Token.Empty, $"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
			}

			var buildContext = new BuildContext
			{
				ReturnType = returnType
			};
			if (argTypesCount > 0)
			{
				for (int i = 0; i < argTypesCount; i++)
				{
					string name = argNames[i];
					Type type = argTypes[i];
					buildContext.Parameters.Add(name, System.Linq.Expressions.Expression.Parameter(type, name));
				}
			}
			return Compile(buildContext, this.Context, this.Options, expression);
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<ScriptContext, T> CompileGlobal<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<ScriptContext, T>> CompileGlobalAsync<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<ScriptContext, T> CompileGlobal<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<ScriptContext, T>> CompileGlobalAsync<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<ScriptContext, T> CompileGlobal<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<ScriptContext, T>> CompileGlobalAsync<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<ScriptContext, T> CompileGlobal<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<ScriptContext, T>> CompileGlobalAsync<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="node"></param>
		/// <returns></returns>
		public Func<ScriptContext, T> CompileGlobal<T>(ITreeNode node)
		{
			var func = CompileGlobal(node);
			if (func == null) return null;
			if (func is Func<ScriptContext, T> t) return t;
			if (func.Method.ReturnType != typeof(T))
			{
				T targetFunc(ScriptContext c) => (T)func.DynamicInvoke(c);
				return targetFunc;
			}
			return (Func<ScriptContext, T>)func;
		}

		public Delegate CompileGlobal(ITokenStream tokenStream)
		{
			var buildContext = new BuildContext();
			BuildOptions buildOptions;
			if ((this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = this.Options;
			}
			else
			{
				buildOptions = new BuildOptions(this.Options)
				{
					CompileMode = ECompileMode.All
				};
			}
			var node = GetSyntaxAnalyzer(this.Context).Build(buildContext, this.Context, buildOptions, this.Options.CreateTokenReader(tokenStream, false));
			var body = node.Build(buildContext, this.Context, buildOptions);
			PoolManage.Return(node);
			return buildContext.Compile(this.Context, buildOptions, body);
		}

		public async Task<Delegate> CompileGlobalAsync(ITokenStream tokenStream, CancellationToken cancellationToken = default)
		{
			var buildContext = new BuildContext();
			BuildOptions buildOptions;
			if ((this.Options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = this.Options;
			}
			else
			{
				buildOptions = new BuildOptions(this.Options)
				{
					CompileMode = ECompileMode.All
				};
			}
			var node = await GetSyntaxAnalyzer(this.Context).BuildAsync(buildContext, this.Context, buildOptions, this.Options.CreateTokenReader(tokenStream, false), cancellationToken).ConfigureAwait(false);
			var body = node.Build(buildContext, this.Context, buildOptions);
			PoolManage.Return(node);
			return buildContext.Compile(this.Context, buildOptions, body);
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<T> Compile<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (string.IsNullOrEmpty(expression)) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = Compile(buildContext, this.Context, this.Options, expression);
			if (func == null) return null;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var buildContext = new BuildContext
			//{
			//	ReturnType = typeof(T)
			//};
			//var func = Compile(buildContext, this.Context, this.Options, expression, cacheTime, cacheKey, cacheVersion);
			//if (func == null) return null;
			//if (this.Options.Standalone ?? false)
			//{
			//	return (Func<T>)func;
			//}
			//T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			//return targetFunc;

			//var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			//if (func == null) return null;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func is Func<T> t1) return t1;
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<T>> CompileAsync<T>(string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression)) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<T> Compile<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null || expression.Length == 0L) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = Compile(buildContext, this.Context, this.Options, expression);
			if (func == null) return null;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<T>> CompileAsync<T>(Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L) return null;

			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = await CompileAsync(buildContext, this.Context, this.Options, expression, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0 && !string.IsNullOrEmpty(cacheKey))
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<T> Compile<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			string s = null;
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey))
				{
					s = expression?.Invoke();
					if (string.IsNullOrEmpty(s)) return default;
					cacheKey = s;
				}
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			if (s == null) s = expression?.Invoke();
			if (string.IsNullOrEmpty(s)) return null;
			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = Compile(buildContext, this.Context, this.Options, s);
			if (func == null) return default;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		///// <summary>
		///// 编译生成委托
		///// </summary>
		///// <typeparam name="T"></typeparam>
		///// <param name="expression"></param>
		///// <param name="cacheTime">
		///// <para>缓存时长</para>
		///// <para>为0表示不使用缓存（默认）；</para>
		///// <para>-1表示永久缓存；</para>
		///// <para>大于0表示缓存时长（单位：毫秒）</para>
		///// </param>
		///// <param name="cacheKey">
		///// 缓存key（如果为空则取表达式字符串）
		///// </param>
		///// <param name="cacheVersion"></param>
		///// <param name="cancellationToken"></param>
		///// <returns></returns>
		//public async Task<Func<T>> CompileAsync<T>(Func<string> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		//{
		//	var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
		//	if (func == null) return null;
		//	if (func is Func<T> t1) return t1;
		//	if (func is Func<ScriptContext, T> t2)
		//	{
		//		T targetFunc() => t2(this.Context);
		//		return targetFunc;
		//	}
		//	if (func.Method.ReturnType != typeof(T))
		//	{
		//		T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
		//		return targetFunc;
		//	}
		//	return (Func<T>)func;
		//}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则不缓存）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <returns></returns>
		public Func<T> Compile<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var s = expression?.Invoke();
			if (s == null) return null;
			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = Compile(buildContext, this.Context, this.Options, s);
			if (func == null) return default;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = CompileGlobal(expression, cacheTime, cacheKey, cacheVersion);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion">
		/// 缓存版本号，如果版本号有变化，则重新编译并缓存
		/// </param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public async Task<Func<T>> CompileAsync<T>(Func<Stream> expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			bool standalone = this.Options.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					T targetFunc1() => ((Func<ScriptContext, T>)d)(this.Context);
					return targetFunc1;
				}
			}

			var s = expression?.Invoke();
			if (s == null) return null;
			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = await CompileAsync(buildContext, this.Context, this.Options, s, cancellationToken).ConfigureAwait(false);
			if (func == null) return default;
			if (standalone) return (Func<T>)func;

			if (cacheTime != 0)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = await CompileGlobalAsync(expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <typeparam name="T"></typeparam>
		/// <param name="node"></param>
		/// <returns></returns>
		public Func<T> Compile<T>(ITreeNode node)
		{
			if (node == null) return null;
			var buildContext = new BuildContext { ReturnType = typeof(T) };
			var func = Compile(buildContext, this.Context, this.Options, node);
			if (func == null) return default;
			if (this.Options.Standalone ?? false) return (Func<T>)func;
			T targetFunc() => ((Func<ScriptContext, T>)func)(this.Context);
			return targetFunc;

			//var func = CompileGlobal(node);
			//if (func == null) return null;
			//if (func is Func<T> t1) return t1;
			//if (func is Func<ScriptContext, T> t2)
			//{
			//	T targetFunc() => t2(this.Context);
			//	return targetFunc;
			//}
			//if (func.Method.ReturnType != typeof(T))
			//{
			//	T targetFunc() => (T)((this.Options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(this.Context));
			//	return targetFunc;
			//}
			//return (Func<T>)func;
		}

		public Delegate Compile(string expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			var lambda = Lambda(expression, argNames, argTypes, returnType);
			return lambda?.Compile();
		}

		public Delegate Compile(Stream expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			var lambda = Lambda(expression, argNames, argTypes, returnType);
			return lambda?.Compile();
		}

		public Delegate Compile(ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			var lambda = Lambda(expression, argNames, argTypes, returnType);
			return lambda?.Compile();
		}

		public TDelegate Compile<TDelegate>(string expression, string[] argNames) where TDelegate : Delegate
		{
			var lambda = Lambda<TDelegate>(expression, argNames);
			return lambda?.Compile();
		}

		public TDelegate Compile<TDelegate>(Stream expression, string[] argNames) where TDelegate : Delegate
		{
			var lambda = Lambda<TDelegate>(expression, argNames);
			return lambda?.Compile();
		}

		public TDelegate Compile<TDelegate>(ITreeNode expression, string[] argNames) where TDelegate : Delegate
		{
			var lambda = Lambda<TDelegate>(expression, argNames);
			return lambda?.Compile();
		}

		public Func<T1, TReturn> Compile<T1, TReturn>(string expression, string argName)
		{
			return (Func<T1, TReturn>)Compile(expression, new[] { argName }, new[] { typeof(T1) }, typeof(TReturn));
		}

		public Func<T1, TReturn> Compile<T1, TReturn>(Stream expression, string argName)
		{
			return (Func<T1, TReturn>)Compile(expression, new[] { argName }, new[] { typeof(T1) }, typeof(TReturn));
		}

		public Func<T1, T2, TReturn> Compile<T1, T2, TReturn>(string expression, string argName1, string argName2)
		{
			return (Func<T1, T2, TReturn>)Compile(expression, new[] { argName1, argName2 }, new[] { typeof(T1), typeof(T2) }, typeof(TReturn));
		}

		public Func<T1, T2, TReturn> Compile<T1, T2, TReturn>(Stream expression, string argName1, string argName2)
		{
			return (Func<T1, T2, TReturn>)Compile(expression, new[] { argName1, argName2 }, new[] { typeof(T1), typeof(T2) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, TReturn> Compile<T1, T2, T3, TReturn>(string expression, string argName1, string argName2, string argName3)
		{
			return (Func<T1, T2, T3, TReturn>)Compile(expression, new[] { argName1, argName2, argName3 }, new[] { typeof(T1), typeof(T2), typeof(T3) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, TReturn> Compile<T1, T2, T3, TReturn>(Stream expression, string argName1, string argName2, string argName3)
		{
			return (Func<T1, T2, T3, TReturn>)Compile(expression, new[] { argName1, argName2, argName3 }, new[] { typeof(T1), typeof(T2), typeof(T3) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, T4, TReturn> Compile<T1, T2, T3, T4, TReturn>(string expression, string argName1, string argName2, string argName3, string argName4)
		{
			return (Func<T1, T2, T3, T4, TReturn>)Compile(expression, new[] { argName1, argName2, argName3, argName4 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, T4, TReturn> Compile<T1, T2, T3, T4, TReturn>(Stream expression, string argName1, string argName2, string argName3, string argName4)
		{
			return (Func<T1, T2, T3, T4, TReturn>)Compile(expression, new[] { argName1, argName2, argName3, argName4 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, T4, T5, TReturn> Compile<T1, T2, T3, T4, T5, TReturn>(string expression, string argName1, string argName2, string argName3, string argName4, string argName5)
		{
			return (Func<T1, T2, T3, T4, T5, TReturn>)Compile(expression, new[] { argName1, argName2, argName3, argName4, argName5 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5) }, typeof(TReturn));
		}

		public Func<T1, T2, T3, T4, T5, TReturn> Compile<T1, T2, T3, T4, T5, TReturn>(Stream expression, string argName1, string argName2, string argName3, string argName4, string argName5)
		{
			return (Func<T1, T2, T3, T4, T5, TReturn>)Compile(expression, new[] { argName1, argName2, argName3, argName4, argName5 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5) }, typeof(TReturn));
		}

		public LambdaExpression Lambda(string expression, Type returnType = null)
		{
			var buildContext = new BuildContext
			{
				ReturnType = returnType
			};
			return Lambda(buildContext, this.Context, this.Options, expression);
		}

		public LambdaExpression Lambda(Stream expression, Type returnType = null)
		{
			var buildContext = new BuildContext
			{
				ReturnType = returnType
			};
			return Lambda(buildContext, this.Context, this.Options, expression);
		}

		public LambdaExpression Lambda(ITreeNode expression, Type returnType = null)
		{
			var buildContext = new BuildContext
			{
				ReturnType = returnType
			};
			return Lambda(buildContext, this.Context, this.Options, expression);
		}

		public LambdaExpression Lambda(string expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			return Lambda(this.Context, this.Options, expression, argNames, argTypes, returnType);
		}

		public LambdaExpression Lambda(Stream expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			return Lambda(this.Context, this.Options, expression, argNames, argTypes, returnType);
		}

		public LambdaExpression Lambda(ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			return Lambda(this.Context, this.Options, expression, argNames, argTypes, returnType);
		}

		public Expression<TDelegate> Lambda<TDelegate>(string expression, string[] argNames) where TDelegate : Delegate
		{
			if (string.IsNullOrEmpty(expression)) return null;
			var delegateType = typeof(TDelegate);
			var argTypes = delegateType.GenericTypeArguments;
			Type returnType;
			if (delegateType.Name.StartsWith("Func"))
			{
				returnType = argTypes[argTypes.Length - 1];
				var tmpTypes = new Type[argTypes.Length - 1];
				Array.Copy(argTypes, 0, tmpTypes, 0, tmpTypes.Length);
				argTypes = tmpTypes;
			}
			else
			{
				returnType = typeof(void);
			}
			return (Expression<TDelegate>)Lambda(expression, argNames, argTypes, returnType);
		}

		public Expression<TDelegate> Lambda<TDelegate>(Stream expression, string[] argNames) where TDelegate : Delegate
		{
			if (expression == null) return null;
			var delegateType = typeof(TDelegate);
			var argTypes = delegateType.GenericTypeArguments;
			Type returnType;
			if (delegateType.Name.StartsWith("Func"))
			{
				returnType = argTypes[argTypes.Length - 1];
				var tmpTypes = new Type[argTypes.Length - 1];
				Array.Copy(argTypes, 0, tmpTypes, 0, tmpTypes.Length);
				argTypes = tmpTypes;
			}
			else
			{
				returnType = typeof(void);
			}
			return (Expression<TDelegate>)Lambda(expression, argNames, argTypes, returnType);
		}

		public Expression<TDelegate> Lambda<TDelegate>(ITreeNode expression, string[] argNames) where TDelegate : Delegate
		{
			if (expression == null) return null;
			var delegateType = typeof(TDelegate);
			var argTypes = delegateType.GenericTypeArguments;
			Type returnType;
			if (delegateType.Name.StartsWith("Func"))
			{
				returnType = argTypes[argTypes.Length - 1];
				var tmpTypes = new Type[argTypes.Length - 1];
				Array.Copy(argTypes, 0, tmpTypes, 0, tmpTypes.Length);
				argTypes = tmpTypes;
			}
			else
			{
				returnType = typeof(void);
			}
			return (Expression<TDelegate>)Lambda(expression, argNames, argTypes, returnType);
		}

		public Expression<Func<T1, TReturn>> Lambda<T1, TReturn>(string expression, string argName)
		{
			return (Expression<Func<T1, TReturn>>)Lambda(expression, new[] { argName }, new[] { typeof(T1) }, typeof(TReturn));
		}

		public Expression<Func<T1, TReturn>> Lambda<T1, TReturn>(Stream expression, string argName)
		{
			return (Expression<Func<T1, TReturn>>)Lambda(expression, new[] { argName }, new[] { typeof(T1) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, TReturn>> Lambda<T1, T2, TReturn>(string expression, string argName1, string argName2)
		{
			return (Expression<Func<T1, T2, TReturn>>)Lambda(expression, new[] { argName1, argName2 }, new[] { typeof(T1), typeof(T2) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, TReturn>> Lambda<T1, T2, TReturn>(Stream expression, string argName1, string argName2)
		{
			return (Expression<Func<T1, T2, TReturn>>)Lambda(expression, new[] { argName1, argName2 }, new[] { typeof(T1), typeof(T2) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, TReturn>> Lambda<T1, T2, T3, TReturn>(string expression, string argName1, string argName2, string argName3)
		{
			return (Expression<Func<T1, T2, T3, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3 }, new[] { typeof(T1), typeof(T2), typeof(T3) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, TReturn>> Lambda<T1, T2, T3, TReturn>(Stream expression, string argName1, string argName2, string argName3)
		{
			return (Expression<Func<T1, T2, T3, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3 }, new[] { typeof(T1), typeof(T2), typeof(T3) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, T4, TReturn>> Lambda<T1, T2, T3, T4, TReturn>(string expression, string argName1, string argName2, string argName3, string argName4)
		{
			return (Expression<Func<T1, T2, T3, T4, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3, argName4 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, T4, TReturn>> Lambda<T1, T2, T3, T4, TReturn>(Stream expression, string argName1, string argName2, string argName3, string argName4)
		{
			return (Expression<Func<T1, T2, T3, T4, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3, argName4 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, T4, T5, TReturn>> Lambda<T1, T2, T3, T4, T5, TReturn>(string expression, string argName1, string argName2, string argName3, string argName4, string argName5)
		{
			return (Expression<Func<T1, T2, T3, T4, T5, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3, argName4, argName5 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5) }, typeof(TReturn));
		}

		public Expression<Func<T1, T2, T3, T4, T5, TReturn>> Lambda<T1, T2, T3, T4, T5, TReturn>(Stream expression, string argName1, string argName2, string argName3, string argName4, string argName5)
		{
			return (Expression<Func<T1, T2, T3, T4, T5, TReturn>>)Lambda(expression, new[] { argName1, argName2, argName3, argName4, argName5 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5) }, typeof(TReturn));
		}

		/// <summary>
		/// 构建语法树
		/// </summary>
		/// <param name="expression"></param>
		/// <returns></returns>
		public ITreeNode BuildNode(string expression)
		{
			return BuildNode(null, this.Context, this.Options, expression);
		}

		/// <summary>
		/// 构建语法树
		/// </summary>
		/// <param name="expression"></param>
		/// <returns></returns>
		public ITreeNode BuildNode(Stream expression)
		{
			return BuildNode(null, this.Context, this.Options, expression);
		}

		/// <summary>
		/// 异步构建语法树
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public Task<ITreeNode> BuildNodeAsync(Stream expression, CancellationToken cancellationToken = default)
		{
			return BuildNodeAsync(null, this.Context, this.Options, expression, cancellationToken);
		}

		/// <summary>
		/// 构建语法树
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <returns></returns>
		public static ITreeNode BuildNode(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression)
		{
			if (buildContext == null) buildContext = new BuildContext();
			var tokenStream = GetTokenStream(scriptContext, expression);
			BuildOptions buildOptions;
			if (options == null) buildOptions = new BuildOptions(DefaultOptions) { CreateFullTreeNode = true };
			else if (options.CreateFullTreeNode ?? false) buildOptions = options;
			else buildOptions = new BuildOptions(options) { CreateFullTreeNode = true };
			var node = GetSyntaxAnalyzer(scriptContext).Build(buildContext, scriptContext, buildOptions, (options ?? DefaultOptions).CreateTokenReader(tokenStream, false));
			if (node is TreeBuilder treeBuilder)
			{
				return treeBuilder.Root;
			}
			return node;
		}

		/// <summary>
		/// 异步构建语法树
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public static async Task<ITreeNode> BuildNodeAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, CancellationToken cancellationToken = default)
		{
			if (buildContext == null) buildContext = new BuildContext();
			var tokenStream = GetTokenStream(scriptContext, expression);
			BuildOptions buildOptions;
			if (options == null) buildOptions = new BuildOptions(DefaultOptions) { CreateFullTreeNode = true };
			if (options.CreateFullTreeNode ?? false) buildOptions = options;
			else buildOptions = new BuildOptions(options) { CreateFullTreeNode = true };
			var node = await GetSyntaxAnalyzer(scriptContext).BuildAsync(buildContext, scriptContext, buildOptions, (options ?? DefaultOptions).CreateTokenReader(tokenStream, false), cancellationToken).ConfigureAwait(false);
			if (node is TreeBuilder treeBuilder)
			{
				return treeBuilder.Root;
			}
			return node;
		}

		/// <summary>
		/// 构建语法树
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <returns></returns>
		public static ITreeNode BuildNode(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression)
		{
			if (buildContext == null) buildContext = new BuildContext();
			var tokenStream = GetTokenStream(scriptContext, expression);
			BuildOptions buildOptions;
			if (options == null) buildOptions = new BuildOptions(Script.DefaultOptions) { CreateFullTreeNode = true };
			else if (options.CreateFullTreeNode ?? false) buildOptions = options;
			else buildOptions = new BuildOptions(options) { CreateFullTreeNode = true };
			var node = GetSyntaxAnalyzer(scriptContext).Build(buildContext, scriptContext, buildOptions, (options ?? DefaultOptions).CreateTokenReader(tokenStream, false));
			if (node is TreeBuilder treeBuilder)
			{
				return treeBuilder.Root;
			}
			return node;
		}

		/// <summary>
		/// 异步构建语法树
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public static async Task<ITreeNode> BuildNodeAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, CancellationToken cancellationToken = default)
		{
			if (buildContext == null) buildContext = new BuildContext();
			var tokenStream = GetTokenStream(scriptContext, expression);
			BuildOptions buildOptions;
			if (options == null) buildOptions = new BuildOptions(Script.DefaultOptions) { CreateFullTreeNode = true };
			if (options.CreateFullTreeNode ?? false) buildOptions = options;
			else buildOptions = new BuildOptions(options) { CreateFullTreeNode = true };
			var node = await GetSyntaxAnalyzer(scriptContext).BuildAsync(buildContext, scriptContext, buildOptions, (options ?? DefaultOptions).CreateTokenReader(tokenStream, false), cancellationToken).ConfigureAwait(false);
			if (node is TreeBuilder treeBuilder)
			{
				return treeBuilder.Root;
			}
			return node;
		}

		public static object Eval(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			return Eval(buildContext, scriptContext, options, expression, out _, cacheTime, cacheKey, cacheVersion);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static object Eval(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (string.IsNullOrEmpty(expression))
			{
				returnType = null;
				return null;
			}
			if (options == null) options = new BuildOptions(DefaultOptions);
			if (cacheTime != 0 || (options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = Compile(buildContext, scriptContext, options, expression, cacheTime, cacheKey, cacheVersion);
				returnType = func.Method.ReturnType;
				try
				{
					return (options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(scriptContext);
				}
				catch (System.Reflection.TargetInvocationException ex)
				{
					throw ex.InnerException;
				}
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			return GetSyntaxAnalyzer(scriptContext).Eval(scriptContext, options, tokenStream, out returnType);
			//return Eval(scriptContext, options, expression, out returnType);
		}

		/// <summary>
		/// 计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="returnType"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static object Eval(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, out Type returnType, int cacheTime = 0, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null)
			{
				returnType = null;
				return null;
			}
			if (options == null) options = new BuildOptions(DefaultOptions);
			if (cacheTime != 0 || (options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = Compile(buildContext, scriptContext, options, expression, cacheTime, cacheKey, cacheVersion);
				returnType = func.Method.ReturnType;
				try
				{
					return (options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(scriptContext);
				}
				catch (System.Reflection.TargetInvocationException ex)
				{
					throw ex.InnerException;
				}
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			return GetSyntaxAnalyzer(scriptContext).Eval(scriptContext, options, tokenStream, out returnType);
			//return Eval(scriptContext, options, expression, out returnType);
		}

		/// <summary>
		/// 异步计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static async Task<EvalResult> EvalAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression))
			{
				return default;
			}
			if (options == null) options = new BuildOptions(DefaultOptions);
			if (cacheTime != 0 || (options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = await CompileAsync(buildContext, scriptContext, options, expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				var value = (options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(scriptContext);
				return new EvalResult(value, func.Method.ReturnType);
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			return await GetSyntaxAnalyzer(scriptContext).EvalAsync(scriptContext, options, tokenStream, cancellationToken).ConfigureAwait(false);
			//return await EvalAsync(scriptContext, options, expression, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// 异步计算表达式，返回结果和类型（结果可能为null，此时returnType可以判断返回类型）
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static async Task<EvalResult> EvalAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, int cacheTime = 0, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null)
			{
				return default;
			}
			if (options == null) options = new BuildOptions(DefaultOptions);
			if (cacheTime != 0 || (options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				var func = await CompileAsync(buildContext, scriptContext, options, expression, cacheTime, cacheKey, cacheVersion, cancellationToken).ConfigureAwait(false);
				var value = (options.Standalone ?? false) ? func.DynamicInvoke() : func.DynamicInvoke(scriptContext);
				return new EvalResult(value, func.Method.ReturnType);
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			return await GetSyntaxAnalyzer(scriptContext).EvalAsync(scriptContext, options, tokenStream, cancellationToken).ConfigureAwait(false);
			//return await EvalAsync(scriptContext, options, expression, cancellationToken).ConfigureAwait(false);
		}

		public static object Eval(ScriptContext context, BuildOptions options, string expression, out Type returnType)
		{
			//var tokenStream = GetTokenStream(context, expression);
			//if (options == null) options = new BuildOptions(DefaultOptions);
			//return GetSyntaxAnalyzer(context).Eval(context, options, tokenStream, out returnType);
			return Eval(null, context, options, expression, out returnType);
		}

		public static Task<EvalResult> EvalAsync(ScriptContext context, BuildOptions options, string expression, CancellationToken cancellationToken = default)
		{
			return EvalAsync(null, context, options, expression, cancellationToken: cancellationToken);
			//var tokenStream = GetTokenStream(context, expression);
			//if (options == null) options = new BuildOptions(DefaultOptions);
			//return await GetSyntaxAnalyzer(context).EvalAsync(context, options, tokenStream, cancellationToken).ConfigureAwait(false);
		}

		public static object Eval(ScriptContext context, BuildOptions options, Stream expression, out Type returnType)
		{
			//var tokenStream = GetTokenStream(context, expression);
			//if (options == null) options = new BuildOptions(DefaultOptions);
			//return GetSyntaxAnalyzer(context).Eval(context, options, tokenStream, out returnType);
			return Eval(null, context, options, expression, out returnType);
		}

		public static Task<EvalResult> EvalAsync(ScriptContext context, BuildOptions options, Stream expression, CancellationToken cancellationToken = default)
		{
			return EvalAsync(null, context, options, expression, cancellationToken: cancellationToken);
			//var tokenStream = GetTokenStream(context, expression);
			//if (options == null) options = new BuildOptions(DefaultOptions);
			//return await GetSyntaxAnalyzer(context).EvalAsync(context, options, tokenStream, cancellationToken).ConfigureAwait(false);
		}

		public static object Eval(ScriptContext context, BuildOptions options, ITokenStream expression, out Type returnType)
		{
			if (options == null) options = new BuildOptions(DefaultOptions);
			return GetSyntaxAnalyzer(context).Eval(context, options, expression, out returnType);
		}

		public static Task<EvalResult> EvalAsync(ScriptContext context, BuildOptions options, ITokenStream expression, CancellationToken cancellationToken = default)
		{
			return GetSyntaxAnalyzer(context).EvalAsync(context, options, expression, cancellationToken);
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static Delegate Compile(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, int cacheTime, string cacheKey = null, string cacheVersion = null)
		{
			if (string.IsNullOrEmpty(expression)) return null;

			bool standalone = options?.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = Compile(buildContext, scriptContext, options, expression);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public static async Task<Delegate> CompileAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, int cacheTime, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (string.IsNullOrEmpty(expression)) return null;

			bool standalone = options?.Standalone ?? false;
			if (cacheTime != 0 && !standalone)
			{
				if (string.IsNullOrEmpty(cacheKey)) cacheKey = expression;
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = await CompileAsync(buildContext, scriptContext, options, expression, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone)
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 编译生成委托
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <returns></returns>
		public static Delegate Compile(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, int cacheTime, string cacheKey = null, string cacheVersion = null)
		{
			if (expression == null || expression.Length == 0L) return null;

			bool standalone = options?.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = Compile(buildContext, scriptContext, options, expression);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		/// <summary>
		/// 异步编译生成委托
		/// </summary>
		/// <param name="buildContext"></param>
		/// <param name="scriptContext"></param>
		/// <param name="options"></param>
		/// <param name="expression"></param>
		/// <param name="cacheTime">
		/// <para>缓存时长</para>
		/// <para>为0表示不使用缓存（默认）；</para>
		/// <para>-1表示永久缓存；</para>
		/// <para>大于0表示缓存时长（单位：毫秒）</para>
		/// </param>
		/// <param name="cacheKey">
		/// 缓存key（如果为空则取表达式字符串）
		/// </param>
		/// <param name="cacheVersion"></param>
		/// <param name="cancellationToken"></param>
		/// <returns></returns>
		public static async Task<Delegate> CompileAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, int cacheTime, string cacheKey = null, string cacheVersion = null, CancellationToken cancellationToken = default)
		{
			if (expression == null || expression.Length == 0L) return null;

			bool standalone = options?.Standalone ?? false;
			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				if (Cache.TryGetValue(cacheKey, cacheVersion, out var d))
				{
					return d;
				}
			}

			var func = await CompileAsync(buildContext, scriptContext, options, expression, cancellationToken).ConfigureAwait(false);
			if (func == null) return null;

			if (cacheTime != 0 && !standalone && !string.IsNullOrEmpty(cacheKey))
			{
				Cache.SetValue(cacheKey, func, cacheTime, cacheVersion);
			}

			return func;
		}

		public static Delegate Compile(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression)
		{
			var lambda = Lambda(buildContext, scriptContext, options, expression);
			return lambda.Compile();
		}

		public static async Task<Delegate> CompileAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, CancellationToken cancellationToken = default)
		{
			return (await LambdaAsync(buildContext, scriptContext, options, expression, cancellationToken).ConfigureAwait(false)).Compile();
		}

		public static Delegate Compile(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression)
		{
			return Lambda(buildContext, scriptContext, options, expression).Compile();
		}

		public static async Task<Delegate> CompileAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, CancellationToken cancellationToken = default)
		{
			return (await LambdaAsync(buildContext, scriptContext, options, expression, cancellationToken).ConfigureAwait(false)).Compile();
		}

		public static Delegate Compile(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, ITreeNode expression)
		{
			var lambda = Lambda(buildContext, scriptContext, options, expression);
			return lambda.Compile();
		}

		public static Delegate Compile(ScriptContext context, BuildOptions options, ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			return Lambda(context, options, expression, argNames, argTypes, returnType)?.Compile();
		}

		public static LambdaExpression Lambda(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression)
		{
			if (buildContext == null) buildContext = new BuildContext();
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			var node = GetSyntaxAnalyzer(scriptContext).Build(buildContext, scriptContext, buildOptions, buildOptions.CreateTokenReader(tokenStream, false));
			var body = node.Build(buildContext, scriptContext, buildOptions);
			PoolManage.Return(node);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(scriptContext, buildOptions, bodys);
		}

		public static async Task<LambdaExpression> LambdaAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, string expression, CancellationToken cancellationToken = default)
		{
			if (buildContext == null) buildContext = new BuildContext();
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			var node = await GetSyntaxAnalyzer(scriptContext).BuildAsync(buildContext, scriptContext, buildOptions, buildOptions.CreateTokenReader(tokenStream, false), cancellationToken).ConfigureAwait(false);
			var body = node.Build(buildContext, scriptContext, buildOptions);
			PoolManage.Return(node);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(scriptContext, buildOptions, bodys);
		}

		public static LambdaExpression Lambda(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression)
		{
			if (buildContext == null) buildContext = new BuildContext();
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			var node = GetSyntaxAnalyzer(scriptContext).Build(buildContext, scriptContext, buildOptions, buildOptions.CreateTokenReader(tokenStream, false));
			var body = node.Build(buildContext, scriptContext, buildOptions);
			PoolManage.Return(node);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(scriptContext, buildOptions, bodys);
		}

		public static async Task<LambdaExpression> LambdaAsync(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, Stream expression, CancellationToken cancellationToken = default)
		{
			if (buildContext == null) buildContext = new BuildContext();
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var tokenStream = GetTokenStream(scriptContext, expression);
			var node = await GetSyntaxAnalyzer(scriptContext).BuildAsync(buildContext, scriptContext, buildOptions, buildOptions.CreateTokenReader(tokenStream, false), cancellationToken).ConfigureAwait(false);
			var body = node.Build(buildContext, scriptContext, buildOptions);
			PoolManage.Return(node);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(scriptContext, buildOptions, bodys);
		}

		public static LambdaExpression Lambda(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, ITreeNode expression)
		{
			if (buildContext == null) buildContext = new BuildContext();
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var body = expression.Build(buildContext, scriptContext, buildOptions);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(scriptContext, buildOptions, bodys);
		}

		public static Expression<Func<T1, TReturn>> Lambda<T1, TReturn>(ScriptContext context, BuildOptions options, string expression, string argName1)
		{
			return (Expression<Func<T1, TReturn>>)Lambda(context, options, expression, new[] { argName1 }, new[] { typeof(T1) }, typeof(TReturn));
		}

		public static Expression<Func<T1, T2, TReturn>> Lambda<T1, T2, TReturn>(ScriptContext context, BuildOptions options, string expression, string argName1, string argName2)
		{
			return (Expression<Func<T1, T2, TReturn>>)Lambda(context, options, expression, new[] { argName1, argName2 }, new[] { typeof(T1), typeof(T2) }, typeof(TReturn));
		}

		public static Expression<Func<T1, T2, T3, TReturn>> Lambda<T1, T2, T3, TReturn>(ScriptContext context, BuildOptions options, string expression, string argName1, string argName2, string argName3)
		{
			return (Expression<Func<T1, T2, T3, TReturn>>)Lambda(context, options, expression, new[] { argName1, argName2, argName3 }, new[] { typeof(T1), typeof(T2), typeof(T3) }, typeof(TReturn));
		}

		public static Expression<Func<T1, T2, T3, T4, TReturn>> Lambda<T1, T2, T3, T4, TReturn>(ScriptContext context, BuildOptions options, string expression, string argName1, string argName2, string argName3, string argName4)
		{
			return (Expression<Func<T1, T2, T3, T4, TReturn>>)Lambda(context, options, expression, new[] { argName1, argName2, argName3, argName4 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4) }, typeof(TReturn));
		}

		public static Expression<Func<T1, T2, T3, T4, T5, TReturn>> Lambda<T1, T2, T3, T4, T5, TReturn>(ScriptContext context, BuildOptions options, string expression, string argName1, string argName2, string argName3, string argName4, string argName5)
		{
			return (Expression<Func<T1, T2, T3, T4, T5, TReturn>>)Lambda(context, options, expression, new[] { argName1, argName2, argName3, argName4, argName5 }, new[] { typeof(T1), typeof(T2), typeof(T3), typeof(T4), typeof(T5) }, typeof(TReturn));
		}

		public static LambdaExpression Lambda(ScriptContext context, BuildOptions options, string expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			if (string.IsNullOrEmpty(expression)) return null;
			int argTypesCount = argTypes == null ? 0 : argTypes.Length;
			int argNamesCount = argNames == null ? 0 : argNames.Length;
			if (argTypesCount != argNamesCount)
			{
				throw new Exceptions.ScriptAnalyzingException(Token.Empty, $"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
			}

			var buildContext = new BuildContext(null)
			{
				ScriptContextParameter = Expression.Variable(typeof(ScriptContext)),
				ReturnType = returnType
			};
			if (argTypesCount > 0)
			{
				for (int i = 0; i < argTypesCount; i++)
				{
					string name = argNames[i];
					Type type = argTypes[i];
					buildContext.Parameters.Add(name, Expression.Parameter(type, name));
				}
			}
			return Lambda(buildContext, context, options, expression);
		}

		public static LambdaExpression Lambda(ScriptContext context, BuildOptions options, Stream expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			if (expression == null) return null;
			int argTypesCount = argTypes == null ? 0 : argTypes.Length;
			int argNamesCount = argNames == null ? 0 : argNames.Length;
			if (argTypesCount != argNamesCount)
			{
				throw new Exceptions.ScriptAnalyzingException(Token.Empty, $"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
			}

			var buildContext = new BuildContext(null)
			{
				ScriptContextParameter = Expression.Variable(typeof(ScriptContext)),
				ReturnType = returnType
			};
			if (argTypesCount > 0)
			{
				for (int i = 0; i < argTypesCount; i++)
				{
					string name = argNames[i];
					Type type = argTypes[i];
					buildContext.Parameters.Add(name, Expression.Parameter(type, name));
				}
			}
			return Lambda(buildContext, context, options, expression);
		}

		public static LambdaExpression Lambda(ScriptContext context, BuildOptions options, ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			return Lambda(null, context, options, expression, argNames, argTypes, returnType);
		}

		public static LambdaExpression Lambda(Type delegateType, ScriptContext context, BuildOptions options, ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		{
			if (expression == null) return null;
			int argTypesCount = argTypes == null ? 0 : argTypes.Length;
			int argNamesCount = argNames == null ? 0 : argNames.Length;
			if (argTypesCount != argNamesCount)
			{
				throw new Exceptions.ScriptAnalyzingException(Token.Empty, $"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
			}

			if (delegateType == typeof(Delegate))
			{
				delegateType = null;
			}

			var buildContext = new BuildContext(null)
			{
				ScriptContextParameter = Expression.Variable(typeof(ScriptContext)),
				DelegateType = delegateType,
				ReturnType = returnType
			};
			if (argTypesCount > 0)
			{
				var delTypes = delegateType?.GetMethod("Invoke").GetParameters();
				for (int i = 0; i < argTypesCount; i++)
				{
					string name = argNames[i];
					Type type = delTypes == null ? argTypes[i] : delTypes[i].ParameterType;
					buildContext.Parameters.Add(name, Expression.Parameter(type, name));
				}
			}
			BuildOptions buildOptions;
			if (options == null)
			{
				buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
			}
			else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
			{
				buildOptions = options;
			}
			else
			{
				buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
			}
			var body = expression.Build(buildContext, context, buildOptions);
			PoolManage.Return(expression);
			var bodys = body == null ? null : new[] { body };
			return buildContext.Build(context, buildOptions, bodys);
		}

		//public static LambdaExpression Lambda(BuildContext buildContext, ScriptContext scriptContext, BuildOptions options, ITreeNode expression, string[] argNames, Type[] argTypes, Type returnType = null)
		//{
		//	if (expression == null) return null;
		//	int argTypesCount = argTypes == null ? 0 : argTypes.Length;
		//	int argNamesCount = argNames == null ? 0 : argNames.Length;
		//	if (argTypesCount != argNamesCount)
		//	{
		//		throw new Exceptions.ScriptAnalyzingException($"argTypes数量[{argTypesCount}]与argNames数量[{argNamesCount}]不一致");
		//	}

		//	if (argTypesCount > 0)
		//	{
		//		for (int i = 0; i < argTypesCount; i++)
		//		{
		//			string name = argNames[i];
		//			Type type = argTypes[i];
		//			buildContext.Parameters.Add(name, Expression.Parameter(type, name));
		//		}
		//	}
		//	BuildOptions buildOptions;
		//	if (options == null)
		//	{
		//		buildOptions = new BuildOptions(DefaultOptions) { CompileMode = ECompileMode.All };
		//	}
		//	else if ((options.CompileMode ?? ECompileMode.None) == ECompileMode.All)
		//	{
		//		buildOptions = options;
		//	}
		//	else
		//	{
		//		buildOptions = new BuildOptions(options) { CompileMode = ECompileMode.All };
		//	}
		//	var body = expression.Build(buildContext, scriptContext, buildOptions);
		//	PoolManage.Return(expression);
		//	var bodys = body == null ? null : new[] { body };
		//	return buildContext.Build(scriptContext, buildOptions, bodys);
		//}

		private static ITokenStream GetTokenStream(ScriptContext context, string expression)
		{
			var charReader = new CharReader(new StringCharStream(expression), true);
			return context.GetTokenStream(charReader) ?? DefaultLexicalAnalyzer.Create(charReader);
		}

		private static ITokenStream GetTokenStream(ScriptContext context, string expression, int currentIndex)
		{
			var charReader = new CharReader(new StringCharStream(expression, currentIndex), true);
			return context.GetTokenStream(charReader) ?? DefaultLexicalAnalyzer.Create(charReader);
		}

		private static ITokenStream GetTokenStream(ScriptContext context, Stream expression)
		{
			var charReader = new CharReader(new StreamCharStream(expression, true), true);
			return context.GetTokenStream(charReader) ?? DefaultLexicalAnalyzer.Create(charReader);
		}

		private static ISyntaxAnalyzer GetSyntaxAnalyzer(ScriptContext context)
		{
			return context.GetSyntaxAnalyzer() ?? DefaultSyntaxAnalyzer;
		}
	}
}
