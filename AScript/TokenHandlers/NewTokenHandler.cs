using AScript.Nodes;
using AScript.Readers;
using AScript.Syntaxs;
using System;
using System.Collections.Generic;
using System.Text;

namespace AScript.TokenHandlers
{
	public class NewTokenHandler : ITokenHandler
	{
		public static readonly NewTokenHandler Instance = new NewTokenHandler();

		public void Build(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			var typeNameToken = e.TokenReader.Read();
			if (!typeNameToken.HasValue)
			{
				throw new Exceptions.ScriptAnalyzingException(e.CurrentToken, $"invalid expression at ({e.CurrentToken.Line},{e.CurrentToken.Column})");
			}
			if (typeNameToken.Value.IsSymbol("{"))
			{
				// 匿名类型
				var initProperties0 = ParseInitProperties(analyzer, e);
				e.TreeBuilder.Add(e.BuildContext, e.ScriptContext, e.Options, e.Control, new NewNode { InitProperties = initProperties0, Token = e.CurrentToken });
				e.IsHandled = true;
				return;
			}
			if (typeNameToken.Value.IsSymbol("["))
			{
				var lengthStatement = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control);
				analyzer.ValidateNextToken(e.TokenReader, "]");
				List<ITreeNode> lengthArgs = null;
				if (lengthStatement != null)
				{
					lengthArgs = new List<ITreeNode> { lengthStatement };
				}
				analyzer.ValidateNextToken(e.TokenReader, "{");
				var initProperties0 = ParseInitProperties(analyzer, e);
				e.TreeBuilder.Add(e.BuildContext, e.ScriptContext, e.Options, e.Control,
					new NewNode { ArrayDimension = 1, InitProperties = initProperties0, Args = lengthArgs, Token = e.CurrentToken });
				e.IsHandled = true;
				return;
			}
			if (typeNameToken.Value.Type != ETokenType.Word)
			{
				throw new Exceptions.ScriptAnalyzingException(typeNameToken.Value, $"invalid expression '{typeNameToken.Value.Value}' at ({typeNameToken.Value.Line},{typeNameToken.Value.Column})");
			}
			var nextToken = e.TokenReader.Read();
			if (!nextToken.HasValue)
			{
				throw new Exceptions.ScriptAnalyzingException(typeNameToken.Value, $"invalid expression near '{typeNameToken.Value.Value}' at ({typeNameToken.Value.Line},{typeNameToken.Value.Column})");
			}
			string typeName = typeNameToken.Value.Value;
			if (nextToken.Value.IsSymbol("."))
			{
				// 带命名空间
				var typeNameBuilder = new StringBuilder(typeName);
				while (true)
				{
					typeNameToken = analyzer.ValidateNextToken(e.TokenReader, ETokenType.Word);
					typeNameBuilder.Append('.');
					typeNameBuilder.Append(typeNameToken.Value.Value);
					nextToken = analyzer.ValidateNextToken(e.TokenReader);
					if (nextToken.Value.IsSymbol(".")) continue;
					break;
				}
				typeName = typeNameBuilder.ToString();
			}
			List<string> genericTypes = null;
			if (nextToken.Value.IsSymbol("<"))
			{
				// 泛型
				genericTypes = new List<string>();
				while (true)
				{
					var genericTypeToken = analyzer.ValidateNextToken(e.TokenReader, ETokenType.Word);
					nextToken = e.TokenReader.Read();
					if (!nextToken.HasValue)
					{
						throw new Exceptions.ScriptAnalyzingException(typeNameToken.Value, $"invalid expression near '{typeNameToken.Value.Value}', expect '>'");
					}
					string genericTypeName = genericTypeToken.Value.Value;
					if (nextToken.Value.IsSymbol("."))
					{
						// 带命名空间
						var genericTypeNameBuilder = new StringBuilder(genericTypeName);
						while (true)
						{
							genericTypeToken = analyzer.ValidateNextToken(e.TokenReader, ETokenType.Word);
							genericTypeNameBuilder.Append('.');
							genericTypeNameBuilder.Append(genericTypeToken.Value.Value);
							nextToken = analyzer.ValidateNextToken(e.TokenReader);
							if (nextToken.Value.IsSymbol(".")) continue;
							break;
						}
						genericTypeName = genericTypeNameBuilder.ToString();
					}
					genericTypes.Add(genericTypeName);
					if (nextToken.Value.IsSymbol(",")) continue;
					if (nextToken.Value.IsSymbol(">")) break;
				}
				nextToken = e.TokenReader.Read();
			}
			IList<ITreeNode> args = null;
			bool contains = false;
			int dimension = 0;
			// 处理数组类型: Type[] 或 Type[length]
			if (nextToken.HasValue && nextToken.Value.IsSymbol("["))
			{
				contains = true;
				dimension = 1;
				var lengthStatement = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control);
				analyzer.ValidateNextToken(e.TokenReader, "]");
				if (lengthStatement != null)
				{
					args = new List<ITreeNode> { lengthStatement };
				}
				//nextToken = e.TokenReader.Read();
				//if (nextToken.HasValue && nextToken.Value.Value != "{")
				//{
				//	e.TokenReader.Back(nextToken.Value);
				//	nextToken = null;
				//}
			}
			else if (nextToken != null && nextToken.Value.IsSymbol("("))
			{
				contains = true;
				args = analyzer.BuildFuncParams(e.BuildContext, e.ScriptContext, e.Options, e.TokenReader, e.Control, e.Ignore);
				//nextToken = e.TokenReader.Read();
				//if (nextToken.HasValue && nextToken.Value.Value != "{")
				//{
				//	e.TokenReader.Back(nextToken.Value);
				//	nextToken = null;
				//}
			}
			if (contains)
			{
				nextToken = e.TokenReader.Read();
				if (nextToken.HasValue && !nextToken.Value.IsSymbol("{"))
				{
					e.TokenReader.Push(nextToken.Value);
					nextToken = null;
				}
			}
			IList<ITreeNode> initProperties = null;
			if (nextToken.HasValue && nextToken.Value.IsSymbol("{"))
			{
				contains = true;
				initProperties = ParseInitProperties(analyzer, e);
			}

			if (!contains)
			{
				throw new Exceptions.ScriptAnalyzingException(nextToken.Value, $"invalid expression '{nextToken.Value.Value}' at ({nextToken.Value.Line},{nextToken.Value.Column})");
			}

			e.TreeBuilder.Add(e.BuildContext, e.ScriptContext, e.Options, e.Control, new NewNode { Name = typeName, GenericTypes = genericTypes, Args = args, ArrayDimension = dimension, InitProperties = initProperties, Token = e.CurrentToken });
			e.IsHandled = true;
		}

		private IList<ITreeNode> ParseInitProperties(DefaultSyntaxAnalyzer analyzer, TokenAnalyzingArgs e)
		{
			var initProperties = new List<ITreeNode>();
			var createTreeNodeOnlyOptions = new BuildOptions(e.Options) { CreateFullTreeNode = true };
			while (true)
			{
				var statement = analyzer.BuildOneStatement(e.BuildContext, e.ScriptContext, createTreeNodeOnlyOptions, e.TokenReader, e.Control);
				if (statement != null)
				{
					if (statement is TreeBuilder tb)
					{
						statement = tb.Root;
					}
					if (statement is OperatorNode op && op.Name == ";")
					{
						statement = op.Left;
					}
					initProperties.Add(statement);
				}
				var nextToken2 = e.TokenReader.Read();
				if (!nextToken2.HasValue)
				{
					throw new Exceptions.ScriptAnalyzingException(new Token(e.TokenReader.CharReader.CurrentLine, e.TokenReader.CharReader.CurrentColumn), $"invalid expression at {e.TokenReader.CharReader.CurrentLine},{e.TokenReader.CharReader.CurrentColumn}, expect '}}'");
				}
				if (nextToken2.Value.IsSymbol(",")) continue;
				if (nextToken2.Value.IsSymbol("}")) break;
				throw new Exceptions.ScriptAnalyzingException(nextToken2.Value, $"invalid expression at {nextToken2.Value.Line},{nextToken2.Value.Column}, expect '}}'");
			}
			return initProperties;
		}
	}
}
