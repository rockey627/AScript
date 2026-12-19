using System;
using System.Collections.Generic;
using AScript.Nodes;
using AScript.Syntaxs;

namespace AScript.TokenHandlers
{
	public class ForTokenHandler : ITokenHandler
	{
		public static readonly ForTokenHandler Instance = new ForTokenHandler();

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			e.IsHandled = true;
			e.End = true;
			if (e.TreeBuilder.Root != null)
			{
				e.TokenReader.Push(e.CurrentToken);
				return;
			}
			//
			var createFullOptions = new BuildOptions(e.Options) { CreateFullTreeNode = true };
			analyzer.ValidateNextToken(e.TokenReader, "(");
			// 执行初始化语句
			var initBuilder = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
			analyzer.TrySkipNextToken(e.TokenReader, ";");
			// 获取条件语句
			var conditionBuilder = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
			analyzer.TrySkipNextToken(e.TokenReader, ";");
			// 获取后置语句
			var postBuilder = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
			var nextToken = analyzer.ValidateNextToken(e.TokenReader);
			if (nextToken.Value.IsSymbol(","))
			{
				// 多条后置语句
				var postNodes = e.Ignore ? null : new List<ITreeNode> { postBuilder };
				while (true)
				{
					postBuilder = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
					postNodes?.Add(postBuilder);
					nextToken = analyzer.ValidateNextToken(e.TokenReader);
					if (nextToken.Value.IsSymbol(",")) continue;
					if (nextToken.Value.IsSymbol(")")) break;
					throw new Exceptions.ScriptAnalyzingException(nextToken.Value, $"invalid expression '{nextToken.Value.Value}' at {nextToken.Value.Line},{nextToken.Value.Column}, expect ')'");
				}
				if (postNodes != null)
				{
					postBuilder = new MultiNode { Nodes = postNodes };
				}
			}
			else if (!nextToken.Value.IsSymbol(")"))
			{
				throw new Exceptions.ScriptAnalyzingException(nextToken.Value, $"invalid expression '{nextToken.Value.Value}' at {nextToken.Value.Line},{nextToken.Value.Column}, expect ')'");
			}
			//analyzer.ValidateNextToken(e.TokenReader, ")");
			// 获取循环体语句
			var bodyBuilder = analyzer.BuildOneStatement2(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore, noblock: true);
			if (!e.Ignore)
			{
				// 判断：for(var i=0; i<10; i++)格式
				// 判断：for(int i=0; i<=10; i+=1)格式
				// 判断：for(int i=10; i>0; i=i-2)格式
				// 符合以上格式则创建ForIntNode
				if (ForIntNode.TryCreateForIntNode(e.BuildContext, e.ScriptContext, e.Options, initBuilder, conditionBuilder, postBuilder, bodyBuilder, out var forIntNode))
				{
					forIntNode.Token = e.CurrentToken;
					e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, forIntNode);
					return;
				}
				//
				var forNode = new ForNode
				{
					Init = initBuilder,
					Condition = conditionBuilder,
					Body = bodyBuilder,
					Post = postBuilder,
					Token = e.CurrentToken
				};
				e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, forNode);
			}
		}

	}
}
