using AScript.Lang.Go.Nodes;
using AScript.Lang.Go.Types;
using AScript.Nodes;
using AScript.Syntaxs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace AScript.Lang.Go.TokenHandlers
{
	/// <summary>
	/// Go函数声明处理器
	/// func name(params) returnType { body }
	/// func name(params) { body }
	/// func (params) { body }
	/// func (params) returnType { body }
	/// func (p Person) setName(name string) returnType { body }
	/// </summary>
	public class GoFuncTokenHandler : ITokenHandler
	{
		public static readonly GoFuncTokenHandler Instance = new GoFuncTokenHandler();

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			e.IsHandled = true;
			e.End = true;
			if (e.TreeBuilder.IsFullStatement())
			{
				e.TokenReader.Push(e.CurrentToken);
				return;
			}

			var token = analyzer.ValidateNextToken(e.TokenReader);

			// 函数名（可选，匿名函数）
			string funcName;
			// 检查是否是匿名函数 func()
			if (token.Value.IsSymbol("("))
			{
				// 匿名函数
				funcName = null;
			}
			else if (token.Value.Type == ETokenType.Word)
			{
				funcName = token.Value.Value;
				analyzer.ValidateNextToken(e.TokenReader, "(");
			}
			else
			{
				throw new Exceptions.ScriptAnalyzingException(token.Value, $"invalid function token '{token.Value.Value}' at ({token.Value.Line},{token.Value.Column})");
			}

			List<GoDefineVarNode> args;
			token = analyzer.ValidateNextToken(e.TokenReader);
			if (token.Value.IsSymbol(")"))
			{
				// 无参数
				args = null;
			}
			else
			{
				// 解析参数列表
				e.TokenReader.Push(token.Value);
				args = GoLang.ParseDefineVars(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
				analyzer.ValidateNextToken(e.TokenReader, ")");
			}
			// 检查返回值类型（可选）
			string returnVarName = null;
			string returnType = null;
			Type returnSystemType = null;
			ClassDefine targetClassDefine = null;
			token = analyzer.ValidateNextToken(e.TokenReader);
			if (token.Value.IsSymbol("("))
			{
				// 命名返回值：(result int)
				var token1 = analyzer.ValidateNextToken(e.TokenReader);
				if (token1.Value.Type == ETokenType.Word)
				{
					var token2 = analyzer.ValidateNextToken(e.TokenReader);
					e.TokenReader.Push(token2.Value);
					if (!token2.Value.IsSymbol(","))
					{
						var type = GoLang.ParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
						analyzer.ValidateNextToken(e.TokenReader, ")");
						returnVarName = token1.Value.Value;
						returnType = type.Name;
						returnSystemType = type.RealType;
					}
				}
				if (returnSystemType == null)
				{
					e.TokenReader.Push(token1.Value);
					// 多返回值
					var returnTypes = new List<GoType>();
					while (true)
					{
						var type = GoLang.ParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
						returnTypes.Add(type);
						token = analyzer.ValidateNextToken(e.TokenReader);
						if (token.Value.IsSymbol(",")) continue;
						if (token.Value.IsSymbol(")")) break;
						throw new Exceptions.ScriptAnalyzingException(token.Value, $"invalid expression '{token.Value.Value}' near func {funcName} at ({token.Value.Line},{token.Value.Column})");
					}
					returnType = $"({string.Join(",", returnTypes.Select(a => a.Name))})";
					returnSystemType = ScriptUtils.GetTupleType(returnTypes.Select(a => a.RealType).ToArray());
				}
			}
			else if (funcName == null && token.Value.Type == ETokenType.Word
				&& args != null && args.Count == 1 && (args[0].SystemType is ClassDefine || args[0].SystemType.IsGenericType && args[0].SystemType.GetGenericTypeDefinition() == typeof(Pointer<>) && args[0].SystemType.GetGenericArguments()[0] is ClassDefine)
				&& (e.TokenReader.Peek()?.IsSymbol("(") ?? false))
			{
				// func (p Person) setName(name string) returnType { body }
				funcName = token.Value.Value;
				if (args[0].SystemType is ClassDefine classDefine)
				{
					targetClassDefine = classDefine;
				}
				else
				{
					targetClassDefine = (ClassDefine)args[0].SystemType.GetGenericArguments()[0];
				}
				List<GoDefineVarNode> realArgs;
				e.TokenReader.Read(); // (
				token = analyzer.ValidateNextToken(e.TokenReader);
				if (token.Value.IsSymbol(")"))
				{
					// 无参数
					realArgs = null;
				}
				else
				{
					e.TokenReader.Push(token.Value);
					realArgs = GoLang.ParseDefineVars(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
					analyzer.ValidateNextToken(e.TokenReader, ")");
				}
				if (realArgs == null) realArgs = args;
				else realArgs.Insert(0, args[0]);
				args = realArgs;

				token = analyzer.ValidateNextToken(e.TokenReader);
				if (token.Value.IsSymbol("("))
				{
					// 命名返回值：(result int)
					var token1 = analyzer.ValidateNextToken(e.TokenReader);
					if (token1.Value.Type == ETokenType.Word)
					{
						var token2 = analyzer.ValidateNextToken(e.TokenReader);
						e.TokenReader.Push(token2.Value);
						if (!token2.Value.IsSymbol(","))
						{
							var type = GoLang.ParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
							analyzer.ValidateNextToken(e.TokenReader, ")");
							returnVarName = token1.Value.Value;
							returnType = type.Name;
							returnSystemType = type.RealType;
						}
					}
					if (returnSystemType == null)
					{
						e.TokenReader.Push(token1.Value);
						// 多返回值
						var returnTypes = new List<GoType>();
						while (true)
						{
							var type = GoLang.ParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore);
							returnTypes.Add(type);
							token = analyzer.ValidateNextToken(e.TokenReader);
							if (token.Value.IsSymbol(",")) continue;
							if (token.Value.IsSymbol(")")) break;
							throw new Exceptions.ScriptAnalyzingException(token.Value, $"invalid expression '{token.Value.Value}' near func {funcName} at ({token.Value.Line},{token.Value.Column})");
						}
						returnType = $"({string.Join(",", returnTypes.Select(a => a.Name))})";
						returnSystemType = ScriptUtils.GetTupleType(returnTypes.Select(a => a.RealType).ToArray());
					}
				}
				else
				{
					e.TokenReader.Push(token.Value);
					if (GoLang.TryParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore, out var goType))
					{
						returnType = goType.Name;
						returnSystemType = goType.RealType;
					}
					else if (token.Value.Type == ETokenType.Word)
					{
						throw new Exceptions.ScriptRuntimeException($"unknown return type {token.Value.Value} of func {funcName} at ({token.Value.Line},{token.Value.Column})");
					}
					else
					{
						returnSystemType = typeof(void);
					}
				}
			}
			else
			{
				e.TokenReader.Push(token.Value);
				if (GoLang.TryParseType(analyzer, e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Ignore, out var goType))
				{
					returnType = goType.Name;
					returnSystemType = goType.RealType;
				}
				else if (token.Value.Type == ETokenType.Word)
				{
					throw new Exceptions.ScriptRuntimeException($"unknown return type {token.Value.Value} of func {funcName} at ({token.Value.Line},{token.Value.Column})");
				}
				else
				{
					returnSystemType = typeof(void);
				}
			}

			// 解析函数体
			analyzer.ValidateNextToken(e.TokenReader, "{");
			var createFullOptions = new BuildOptions(e.Options) { CreateFullTreeNode = true };
			var body = analyzer.BuildMultiStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
			analyzer.ValidateNextToken(e.TokenReader, "}");

			// 匿名方法判断是否立即调用
			if (string.IsNullOrEmpty(funcName))
			{
				token = e.TokenReader.Read();
				if (token.HasValue)
				{
					if (token.Value.IsSymbol("("))
					{
						// 解析参数列表
						var callArgs = analyzer.BuildFuncParams(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore);
						if (!e.Ignore)
						{
							var defineNode = new DefineFuncNode
							{
								Name = funcName,
								Args = args?.ToArray(),
								Body = body,
								ReturnVarName = returnVarName,
								ReturnSystemType = returnSystemType,
								ReturnType = returnType
							};
							var callNode = new CallFuncNode
							{
								Method = defineNode,
								Args = callArgs?.ToArray()
							};
							e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, callNode);
						}
						return;
					}
					e.TokenReader.Push(token.Value);
				}
			}

			if (!e.Ignore)
			{
				var defineNode = new DefineFuncNode
				{
					Name = funcName,
					Args = args?.ToArray(),
					Body = body,
					ReturnVarName = returnVarName,
					ReturnSystemType = returnSystemType,
					ReturnType = returnType,
					TargetClassDefine = targetClassDefine
				};
				e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, defineNode);
			}
		}
	}
}
