using AScript.Nodes;
using AScript.Syntaxs;
using System;

namespace AScript.TokenHandlers
{
	/// <summary>
	/// do ... while(condition);
	/// </summary>
	public class DoTokenHandler : ITokenHandler
	{
		public static readonly DoTokenHandler Instance = new DoTokenHandler();

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			e.IsHandled = true;
			e.End = true;
			if (e.TreeBuilder.Root != null)
			{
				e.TokenReader.Push(e.CurrentToken);
				return;
			}

			var createFullOptions = e.Options.CreateFullTreeNode ?? false ? e.Options : new BuildOptions(e.Options) { CreateFullTreeNode = true };
			var body = analyzer.BuildOneStatement2(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, null, e.Ignore, noblock: true);
			var nextToken = analyzer.ValidateNextToken(e.TokenReader);
			if (nextToken.Value.IsSymbol(";"))
			{
				analyzer.ValidateNextToken(e.TokenReader, "while");
			}
			else
			{
				nextToken.Value.ValidateSymbol("while");
			}
			analyzer.ValidateNextToken(e.TokenReader, "(");
			var condition = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, null, e.Ignore);
			analyzer.ValidateNextToken(e.TokenReader, ")");
			if (!e.Ignore)
			{
				var whileNode = new WhileNode { Condition = condition, Body = body, IsDoWhile = true, Token = e.CurrentToken };
				e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, whileNode);
			}
		}
	}
}
