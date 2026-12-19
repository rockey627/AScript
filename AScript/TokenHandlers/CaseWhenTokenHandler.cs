using AScript.Nodes;
using AScript.Syntaxs;
using System;
using System.Collections.Generic;

namespace AScript.TokenHandlers
{
	/// <summary>
	/// case(value) {
	/// when v1:
	/// when v2:
	/// default:
	/// }
	/// </summary>
	public class CaseWhenTokenHandler : ITokenHandler
	{
		public static readonly CaseWhenTokenHandler Instance = new CaseWhenTokenHandler();

		private readonly HashSet<string> _BodyEndTokens;
		private readonly HashSet<string> _TestEndTokens = new HashSet<string> { ":" };

		private readonly string _WhenNodeName;
		private readonly bool _NoReturn;

		public CaseWhenTokenHandler() : this("when", false) { }
		public CaseWhenTokenHandler(string whenNodeName, bool noReturn)
		{
			_WhenNodeName = whenNodeName;
			_NoReturn = noReturn;
			_BodyEndTokens = new HashSet<string> { whenNodeName, "default" };
		}

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			e.IsHandled = true;
			if (e.TreeBuilder.IsFullStatement())
			{
				e.End = true;
				e.TokenReader.Push(e.CurrentToken);
				return;
			}

			var token = analyzer.ValidateNextToken(e.TokenReader);
			if (token.Value.Type == ETokenType.Word)
			{
				e.TokenReader.Push(token.Value);
			}
			var caseValue = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore);
			if (token.Value.IsSymbol("("))
			{
				analyzer.ValidateNextToken(e.TokenReader, ")");
			}
			analyzer.ValidateNextToken(e.TokenReader, "{");
			ITreeNode defaultBody = null;
			List<Tuple<IList<ITreeNode>, ITreeNode>> whens = null;
			var createFullOptions = (e.Options.CreateFullTreeNode ?? false) ? e.Options : new BuildOptions(e.Options) { CreateFullTreeNode = true };
			IList<ITreeNode> currentTests = null;
			bool hasCase = false;
			while (true)
			{
				token = e.TokenReader.Read();
				if (token.Value.IsSymbol("}")) break;
				if (token.Value.IsSymbol(_WhenNodeName))
				{
					hasCase = true;
					var test = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore, _TestEndTokens);
					if (!e.Ignore)
					{
						if (currentTests == null) currentTests = new List<ITreeNode>();
						currentTests.Add(test);
					}
					token = analyzer.ValidateNextToken(e.TokenReader);
					if (token.Value.IsSymbol(","))
					{
						while (true)
						{
							test = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore, _TestEndTokens);
							if (!e.Ignore)
							{
								currentTests.Add(test);
							}
							token = analyzer.ValidateNextToken(e.TokenReader);
							if (token.Value.IsSymbol(",")) continue;
							break;
						}
					}
					e.TokenReader.Push(token.Value);
					analyzer.ValidateNextToken(e.TokenReader, ":");
					var body = analyzer.BuildMultiStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore, _BodyEndTokens);
					analyzer.TrySkipNextToken(e.TokenReader, ";");
					if (!e.Ignore)
					{
						if (whens == null) whens = new List<Tuple<IList<ITreeNode>, ITreeNode>>();
						if (body != null && (!(body is TreeBuilder treeBuilder) || treeBuilder.Root != null))
						{
							whens.Add(Tuple.Create(currentTests, body));
							currentTests = null;
						}
					}
				}
				else if (token.Value.IsSymbol("default"))
				{
					analyzer.ValidateNextToken(e.TokenReader, ":");
					defaultBody = analyzer.BuildMultiStatement(e.BuildContext, e.ScriptContext, createFullOptions, e.TokenReader, e.Control, e.Ignore);
				}
				else
				{
					throw new Exceptions.ScriptAnalyzingException(token.Value, $"invalid expression '{token.Value.Value}' at ({token.Value.Line},{token.Value.Column})");
				}
			}
			if (!hasCase)
			{
				throw new Exceptions.ScriptAnalyzingException(e.CurrentToken, $"invalid expression case at ({e.CurrentToken.Line},{e.CurrentToken.Column}), expect when");
			}
			if (!e.Ignore)
			{
				var caseWhenNode = new CaseWhenNode { CaseValue = caseValue, DefaultBody = defaultBody, Whens = whens, NoReturn = _NoReturn };
				e.TreeBuilder.AddData(e.BuildContext, e.ScriptContext, e.Options, e.Control, caseWhenNode);
			}
		}
	}
}
