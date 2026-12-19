using AScript.Nodes;
using AScript.Syntaxs;
using System;
using System.Collections.Generic;

namespace AScript.Lang.Python3.TokenHandlers
{
	/// <summary>
	/// for x in [1, 2, 3]:
	/// </summary>
	public class Python3ForTokenHandler : ITokenHandler
	{
		public static readonly Python3ForTokenHandler Instance = new Python3ForTokenHandler();

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			e.IsHandled = true;
			e.End = true;
			if (e.TreeBuilder.Root != null)
			{
				e.TokenReader.Push(e.CurrentToken);
				return;
			}
			var nextToken = e.TokenReader.Read();
			if (!nextToken.HasValue)
			{
				throw new Exceptions.ScriptAnalyzingException(e.CurrentToken, $"invalid {e.CurrentToken.Value} expression at ({e.CurrentToken.Line},{e.CurrentToken.Column})");
			}
			if (nextToken.Value.Type != ETokenType.Word)
			{
				throw new Exceptions.ScriptAnalyzingException(e.CurrentToken, $"invalid '{nextToken.Value.Value}' of {e.CurrentToken.Value} expression at ({nextToken.Value.Line},{nextToken.Value.Column})");
			}
			var varName = nextToken.Value.Value;
			List<DefineVarNode> varDefines = null;

			// 检查是否是变量名列表 (for x, y, z in ...)
			nextToken = e.TokenReader.Read();

			if (nextToken.HasValue && nextToken.Value.IsSymbol(","))
			{
				if (!e.Ignore)
				{
					varDefines = new List<DefineVarNode>();
					varDefines.Add(PoolManage.CreateDefineVarNode(varName, null, typeof(object)));
				}
				while (nextToken.HasValue && nextToken.Value.IsSymbol(","))
				{
					var varToken = e.TokenReader.Read();
					if (!varToken.HasValue || varToken.Value.Type != ETokenType.Word || varToken.Value.Value == "in")
					{
						throw new Exceptions.ScriptAnalyzingException(varToken.Value, $"invalid variable name at ({varToken.Value.Line},{varToken.Value.Column})");
					}
					if (!e.Ignore)
					{
						varName = varToken.Value.Value;
						varDefines.Add(PoolManage.CreateDefineVarNode(varName, null, typeof(object)));
					}
					nextToken = e.TokenReader.Read();
				}
			}

			if (!nextToken.HasValue)
			{
				throw new Exceptions.ScriptAnalyzingException(new Token(e.TokenReader.CharReader.CurrentLine, e.TokenReader.CharReader.CurrentColumn), $"invalid {e.CurrentToken.Value} expression at ({e.TokenReader.CharReader.CurrentLine},{e.TokenReader.CharReader.CurrentColumn})");
			}
			if (!nextToken.Value.IsSymbol("in"))
			{
				throw new Exceptions.ScriptAnalyzingException(nextToken.Value, $"invalid {nextToken.Value.Value} of {e.CurrentToken.Value} expression at ({nextToken.Value.Line},{nextToken.Value.Column})");
			}
			//analyzer.ValidateNextToken(e.TokenReader, "in");
			// 
			var listBuilder = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore, endTokens: Python3Lang.EndTokens);
			analyzer.ValidateNextToken(e.TokenReader, ":");
			var createFullTreeNodeOptions = new BuildOptions(e.Options) { CreateFullTreeNode = true };
			var bodyBuilder = Python3Lang.BuildSubBlock(e.CurrentToken.Column, analyzer, e.BuildContext, e.ScriptContext, createFullTreeNodeOptions, e.TokenReader, e.Control, e.Ignore, endTokens: Python3Lang.EndTokens);

			if (!e.Ignore)
			{
				var foreachNode = new ForeachNode
				{
					VarDefine = varDefines == null ? PoolManage.CreateDefineVarNode(varName, null, typeof(object)) : null,
					VarDefines = varDefines,
					Collection = listBuilder,
					Body = bodyBuilder
				};
				e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, foreachNode);
			}
		}
	}
}
