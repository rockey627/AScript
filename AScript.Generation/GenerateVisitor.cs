using AScript.Nodes;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace AScript.Generation
{
	public class GenerateVisitor
	{
		private readonly Generator _generator;
		private readonly TextWriter _writer;

		private bool _method_writed;
		private bool _newline = true;
		/// <summary>
		/// 作为返回值的表达式节点
		/// </summary>
		private ITreeNode _returnExpression;

		/// <summary>
		/// 查询语句中的透明标识符与其包含的变量
		/// </summary>
		private Dictionary<string, List<string>> _transparentVars;

		/// <summary>
		/// 是否输出合法的标识符（透明标识符不是合法的C#标识符）
		/// </summary>
		private bool _sanitizeIdentifiers;

		/// <summary>
		/// LINQ扩展方法，第一个参数为数据源，脚本中以函数形式调用时按扩展方法输出
		/// </summary>
		private static readonly HashSet<string> _LinqExtensionMethods = new HashSet<string>
		{
			"DefaultIfEmpty", "Where", "Select", "SelectMany", "OrderBy", "OrderByDescending",
			"ThenBy", "ThenByDescending", "GroupBy", "Join", "GroupJoin", "Take", "Skip",
			"Distinct", "Concat", "Union", "Except", "Intersect", "Reverse", "Cast", "OfType",
			"ToList", "ToArray", "ToDictionary", "Count", "LongCount", "First", "FirstOrDefault",
			"Last", "LastOrDefault", "Single", "SingleOrDefault", "Any", "All", "Sum", "Min",
			"Max", "Average", "ElementAt", "ElementAtOrDefault", "Contains", "SequenceEqual"
		};

		/// <summary>
		/// 缩进符
		/// </summary>
		public string Indentation { get; set; }

		public GenerateVisitor(Generator generator, TextWriter writer)
		{
			_generator = generator;
			_writer = writer;
		}

		public virtual void Generate(ITreeNode node)
		{
			// 将语句链展开为语句列表
			var statements = ExpandStatements(node);
			// 前面的函数定义为类成员方法，入口方法在函数定义之后输出
			int index = 0;
			while (index < statements.Count)
			{
				if (statements[index] is DefineFuncNode defineFuncNode && !IsAnonymousFunc(defineFuncNode))
				{
					WriteIndentation();
					VisitDefineFuncNode(defineFuncNode);
					index++;
					if (index < statements.Count)
					{
						// 函数定义后空一行
						_writer.WriteLine();
					}
					continue;
				}
				break;
			}
			// 后面的语句写入入口方法
			if (index >= statements.Count) return;
			var body = statements.GetRange(index, statements.Count - index);
			// 最后一条语句
			ITreeNode lastStatement = body[body.Count - 1];
			// 最后一条语句（包含末尾语句块中的语句）
			ITreeNode lastExpression = GetDeepLastStatement(lastStatement);
			if (!_generator.IsMethodReturnVoid() && IsReturnExpression(lastExpression))
			{
				// 最后一条语句为表达式时，作为入口方法的返回值
				_returnExpression = lastExpression;
			}
			try
			{
				WriteMethodStart();
				for (int i = 0; i < body.Count; i++)
				{
					ITreeNode statement = body[i];
					Visit(statement);
					if (i < body.Count - 1)
					{
						// 非最后一条语句，输出结束符
						WriteStatementEnd(statement);
					}
				}
			}
			finally
			{
				_returnExpression = null;
			}
			// 入口方法结束
			if (NeedStatementEnd(lastStatement))
			{
				_writer.WriteLine(";");
			}
			this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
			_writer.Write(this.Indentation);
			_writer.WriteLine("}");
		}

		/// <summary>
		/// 将语句链展开为语句列表
		/// </summary>
		/// <param name="node">语句链节点</param>
		private static List<ITreeNode> ExpandStatements(ITreeNode node)
		{
			var statements = new List<ITreeNode>();
			ExpandStatements(node, statements);
			return statements;
		}

		/// <summary>
		/// 将语句链展开为语句列表
		/// </summary>
		/// <param name="node">语句链节点</param>
		/// <param name="statements">语句列表</param>
		private static void ExpandStatements(ITreeNode node, List<ITreeNode> statements)
		{
			if (node == null) return;
			if (node is TreeBuilder treeBuilder)
			{
				// 语句构建器，展开其根节点
				ExpandStatements(treeBuilder.Root, statements);
				return;
			}
			if (node is OperatorNode operatorNode && operatorNode.Name == ";")
			{
				// 左子树为语句链的其余部分，右子树为最后一条语句
				ExpandStatements(operatorNode.Left, statements);
				if (operatorNode.Right != null)
				{
					statements.Add(operatorNode.Right);
				}
				return;
			}
			statements.Add(node);
		}

		/// <summary>
		/// 输出节点内容，节点为表达式时输出其内容，不输出方法头
		/// </summary>
		/// <param name="node">节点</param>
		public void WriteNode(ITreeNode node)
		{
			if (node == null) return;
			bool oldNewline = _newline;
			_newline = false;
			try
			{
				Visit(node);
			}
			finally
			{
				_newline = oldNewline;
			}
		}

		/// <summary>
		/// 输出节点内容
		/// </summary>
		protected virtual void Visit(ITreeNode node)
		{
			if (node == null) return;
			if (node is TreeBuilder treeBuilder)
			{
				// 语句构建器，输出其根节点
				Visit(treeBuilder.Root);
				return;
			}
			if (node is DefineFuncNode defineFuncNode)
			{
				if (IsAnonymousFunc(defineFuncNode))
				{
					// 匿名函数（lambda）：内联输出
					VisitLambda(defineFuncNode);
					return;
				}
				// 函数定义为类成员方法，入口方法在函数定义之后输出
				WriteIndentation();
				VisitDefineFuncNode(defineFuncNode);
				return;
			}
			if (node is OperatorNode opNode && opNode.Name == ";")
			{
				// 语句链
				VisitStatementChain(opNode);
				return;
			}
			if (_newline)
			{
				_newline = false;
				_writer.Write(this.Indentation);
			}
			if (node == _returnExpression)
			{
				// 最后一条语句为表达式时，作为返回值
				_writer.Write("return ");
			}
			switch (node)
			{
				case DefineVarNode defineVarNode:
					VisitDefineVarNode(defineVarNode);
					break;
				case VariableNode variableNode:
					VisitVariableNode(variableNode);
					break;
				case OperatorNode operatorNode:
					VisitOperatorNode(operatorNode);
					break;
				case ObjectNode objectNode:
					VisitObjectNode(objectNode);
					break;
				case NewNode newNode:
					VisitNewNode(newNode);
					break;
				case CallFuncNode callFuncNode:
					VisitCallFuncNode(callFuncNode);
					break;
				case BlockNode blockNode:
					VisitBlockNode(blockNode);
					break;
				case IfNode ifNode:
					VisitIfNode(ifNode);
					break;
				case ForNode forNode:
					VisitForNode(forNode);
					break;
				case ForIntNode forIntNode:
					VisitForIntNode(forIntNode);
					break;
				case WhileNode whileNode:
					VisitWhileNode(whileNode);
					break;
				case ForeachNode foreachNode:
					VisitForeachNode(foreachNode);
					break;
				case ReturnNode returnNode:
					VisitReturnNode(returnNode);
					break;
				case BreakNode breakNode:
					VisitBreakNode(breakNode);
					break;
				case ContinueNode continueNode:
					VisitContinueNode(continueNode);
					break;
				case TryNode tryNode:
					VisitTryNode(tryNode);
					break;
				case ThrowNode throwNode:
					VisitThrowNode(throwNode);
					break;
				case QueryNode queryNode:
					VisitQueryNode(queryNode);
					break;
				default:
					throw new NotSupportedException($"not supported node '{node.GetType().Name}'");
			}
		}

		/// <summary>
		/// 输出语句链
		/// </summary>
		/// <param name="chain">语句链节点，左子树为语句链的其余部分，右子树为最后一条语句</param>
		private void VisitStatementChain(OperatorNode chain)
		{
			if (chain.Left != null)
			{
				// 左子树为语句链的其余部分
				Visit(chain.Left);
				// 其结束符由语句链统一输出
				WriteStatementEnd(GetLastStatement(chain.Left));
			}
			if (chain.Right != null)
			{
				// 右子树为最后一条语句，其结束符由入口方法输出时统一处理
				Visit(chain.Right);
			}
		}

		/// <summary>
		/// 输出语句的结束符
		/// </summary>
		/// <param name="statement">语句</param>
		private void WriteStatementEnd(ITreeNode statement)
		{
			// 结束符结束的语句：语句块、if 语句、循环语句、函数定义以 '}' 结束，不需要结束符
			if (statement is ReturnNode || statement is BreakNode || statement is ContinueNode || statement is ThrowNode)
			{
				// return、break、continue、throw 语句自带结束符
			}
			else if (EndsWithBlock(statement))
			{
				if (statement is DefineFuncNode)
				{
					// 函数定义后空一行
					_writer.WriteLine();
				}
			}
			else
			{
				_writer.Write(";");
				_writer.WriteLine();
			}
			_newline = true;
		}

		/// <summary>
		/// 判断语句是否以 '}' 结束
		/// </summary>
		private static bool EndsWithBlock(ITreeNode statement)
		{
			// 语句块、函数定义
			if (statement is BlockNode) return true;
			if (statement is DefineFuncNode) return true;
			// try 语句
			if (statement is TryNode) return true;
			// if 语句
			if (statement is IfNode) return true;
			// 循环语句
			if (statement is ForIntNode) return true;
			if (statement is ForNode) return true;
			if (statement is WhileNode) return true;
			if (statement is ForeachNode) return true;
			return false;
		}

		protected virtual void VisitThrowNode(ThrowNode throwNode)
		{
		// throw 异常对象;
		_writer.Write("throw");
		if (throwNode.ExceptionNode != null)
		{
			_writer.Write(" ");
			_newline = false;
			Visit(throwNode.ExceptionNode);
		}
		_writer.WriteLine(";");
		_newline = true;
	}

		protected virtual void VisitTryNode(TryNode tryNode)
		{
			// try
			_writer.Write("try");
			_writer.WriteLine();
			_newline = true;
			WriteStatementBlock(tryNode.TryBody);
			// catch
			if (tryNode.CatchNodes != null)
			{
				for (int i = 0; i < tryNode.CatchNodes.Count; i++)
				{
					var catchNode = tryNode.CatchNodes[i];
					WriteIndentation();
					_writer.Write("catch");
					WriteCatchException(catchNode.Item1);
					_writer.WriteLine();
					_newline = true;
					WriteStatementBlock(catchNode.Item2);
				}
			}
			// finally
			if (tryNode.FinallyBody != null)
			{
				WriteIndentation();
				_writer.Write("finally");
				_writer.WriteLine();
				_newline = true;
				WriteStatementBlock(tryNode.FinallyBody);
			}
			_newline = true;
		}

		/// <summary>
		/// 输出 catch 语句的异常变量：catch (Exception ex)
		/// </summary>
		/// <param name="exVar">异常变量，catch 语句未声明异常变量时为空</param>
		private void WriteCatchException(DefineVarNode exVar)
		{
			if (exVar == null) return;
			string typeName = exVar.Type;
			if (string.IsNullOrEmpty(typeName))
			{
				if (exVar.SystemType != null)
				{
					typeName = GenerateTypes.GetTypeName(exVar.SystemType);
				}
			}
			else
			{
				typeName = GetTypeName(typeName);
			}
			if (string.IsNullOrEmpty(typeName)) return;
			_writer.Write(" (");
			_writer.Write(typeName);
			if (!string.IsNullOrEmpty(exVar.Name))
			{
				_writer.Write(" ");
				_writer.Write(exVar.Name);
			}
			_writer.Write(")");
		}

		protected virtual void VisitObjectNode(ObjectNode objectNode)
		{
			var obj = objectNode.Data;
			if (obj == null) _writer.Write("null");
			else if (obj is string s)
			{
				WriteStringLiteral(s);
			}
			else if (obj is decimal d)
			{
				_writer.Write(d.ToString());
				_writer.Write("m");
			}
			else if (obj is float f)
			{
				_writer.Write(f.ToString());
				_writer.Write("f");
			}
			else if (obj is bool b)
			{
				_writer.Write(b ? "true" : "false");
			}
			else
			{
				_writer.Write(obj.ToString());
			}
		}

		/// <summary>
		/// 输出字符串字面量，多行字符串使用逐字字符串
		/// </summary>
		private void WriteStringLiteral(string value)
		{
			if (value == null)
			{
				_writer.Write("null");
				return;
			}
			//if (value.IndexOf('\n') >= 0 || value.IndexOf('\r') >= 0)
			//{
			//	// 逐字字符串：双引号需要转义为两个双引号
			//	_writer.Write("@\"");
			//	_writer.Write(value.Replace("\"", "\"\""));
			//	_writer.Write("\"");
			//	return;
			//}
			_writer.Write("\"");
			for (int i = 0; i < value.Length; i++)
			{
				char c = value[i];
				switch (c)
				{
					case '\\': _writer.Write("\\\\"); break;
					case '"': _writer.Write("\\\""); break;
					case '\t': _writer.Write("\\t"); break;
					case '\r': _writer.Write("\\r"); break;
					case '\n': _writer.Write("\\n"); break;
					default: _writer.Write(c); break;
				}
			}
			_writer.Write("\"");
		}

		protected virtual void VisitVariableNode(VariableNode variableNode)
		{
			_writer.Write(variableNode.Name);
		}

		protected virtual void VisitDefineVarNode(DefineVarNode defineVarNode)
		{
			var type = defineVarNode.EvalType(_generator.Context);
			if (type == typeof(object)) _writer.Write("var");
			else _writer.Write(GenerateTypes.GetTypeName(type));
			_writer.Write(" ");
			_writer.Write(defineVarNode.Name);
		}

		protected virtual void VisitOperatorNode(OperatorNode operatorNode)
		{
			// 自增、自减运算符与操作数之间没有空格：i++、++i
			bool isIncDec = operatorNode.Name == "++" || operatorNode.Name == "--";
			// 索引访问：list[0]
			bool isIndex = operatorNode.Name == "[]";
			// 成员访问：obj.Name
			bool isMemberAccess = operatorNode.Name == "." || operatorNode.Name == "?.";
			if (isMemberAccess)
			{
				// 查询语句中的透明标识符还原为原始的变量名
				if (operatorNode.Name == "."
					&& TryResolveTransparentIdentifier(operatorNode, out string varName, out List<string> members))
				{
					_writer.Write(varName);
					for (int i = 0; i < members.Count; i++)
					{
						_writer.Write(".");
						_writer.Write(members[i]);
					}
					return;
				}
			}
			if (operatorNode.Left != null)
			{
				Visit(operatorNode.Left);
				if (!isIncDec && !isIndex && !isMemberAccess)
				{
					_writer.Write(" ");
				}
			}
			if (isIndex)
			{
				_writer.Write("[");
				if (operatorNode.Right != null)
				{
					Visit(operatorNode.Right);
				}
				_writer.Write("]");
				return;
			}
			if (isMemberAccess)
			{
				_writer.Write(operatorNode.Name);
				if (operatorNode.Right != null)
				{
					Visit(operatorNode.Right);
				}
				return;
			}
			_writer.Write(operatorNode.Name);
			if (operatorNode.Right != null)
			{
				if (!isIncDec)
				{
					_writer.Write(" ");
				}
				Visit(operatorNode.Right);
			}
		}

		protected virtual void VisitBlockNode(BlockNode blockNode)
		{
			// 语句块
			WriteStatementBlock(blockNode.Block);
		}

		/// <summary>
		/// 输出语句块
		/// </summary>
		/// <param name="block">语句块内容</param>
		/// <param name="newLineAfterClose">语句块结束后是否换行，do...while 时为 false</param>
		private void WriteStatementBlock(ITreeNode block, bool newLineAfterClose = true)
		{
			WriteIndentation();
			_writer.WriteLine("{");
			this.Indentation += "\t";
			_newline = true;
			if (block != null)
			{
				Visit(block);
			}
			if (!_newline)
			{
				// 块内最后一条语句没有结束符
				_writer.WriteLine(";");
				_newline = true;
			}
			// 还原缩进，语句块结束后后续代码继续按原缩进输出
			this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
			_writer.Write(this.Indentation);
			if (newLineAfterClose)
			{
				_writer.WriteLine("}");
				_newline = true;
			}
			else
			{
				_writer.Write("}");
				_newline = false;
			}
		}

		protected virtual void VisitQueryNode(QueryNode queryNode)
		{
			var parser = new QueryParser();
			if (!parser.TryParse(queryNode))
			{
				// 不支持的查询语句结构，按方法语法输出
				VisitQueryMethodSyntax(queryNode);
				return;
			}
			var oldTransparentVars = _transparentVars;
			_transparentVars = parser.TransparentVars;
			try
			{
				// from 子句
				_writer.Write("from ");
				_writer.Write(parser.FirstVarName);
				_writer.Write(" in ");
				Visit(parser.Source);
				// 其余子句按C#查询语法的顺序输出
				foreach (var clause in parser.GetOrderedClauses())
				{
					switch (clause.Kind)
					{
						case "from":
							WriteQueryClauseLine();
							_writer.Write("from ");
							_writer.Write(clause.VarName);
							_writer.Write(" in ");
							VisitQuerySource(clause.Source);
							break;
						case "join":
							WriteQueryClauseLine();
							_writer.Write("join ");
							_writer.Write(clause.VarName);
							_writer.Write(" in ");
							VisitQuerySource(clause.Source);
							_writer.Write(" on ");
							Visit(clause.Key1);
							_writer.Write(" equals ");
							Visit(clause.Key2);
							if (!string.IsNullOrEmpty(clause.IntoName))
							{
								// 分组连接：join ... into 分组变量
								_writer.Write(" into ");
								_writer.Write(clause.IntoName);
							}
							break;
						case "where":
							WriteQueryClauseLine();
							_writer.Write("where ");
							Visit(clause.Body);
							break;
						case "orderby":
							WriteQueryClauseLine();
							_writer.Write("orderby ");
							Visit(clause.Body);
							_writer.Write(clause.Descending ? " descending" : " ascending");
							break;
						case "thenby":
							_writer.Write(", ");
							Visit(clause.Body);
							_writer.Write(clause.Descending ? " descending" : " ascending");
							break;
						case "groupby":
							WriteQueryClauseLine();
							_writer.Write("group ");
							if (clause.Element != null)
							{
								Visit(clause.Element);
							}
							else
							{
								// 分组元素为当前变量
								_writer.Write(clause.ScopeVar);
							}
							_writer.Write(" by ");
							Visit(clause.Body);
							if (!string.IsNullOrEmpty(clause.IntoName))
							{
								_writer.Write(" into ");
								_writer.Write(clause.IntoName);
							}
							break;
						case "select":
							WriteQueryClauseLine();
							_writer.Write("select ");
							if (clause.Body != null)
							{
								WriteQuerySelectBody(clause.Body);
							}
							else
							{
								_writer.Write(clause.VarName);
							}
							break;
					}
				}
			}
			finally
			{
				_transparentVars = oldTransparentVars;
			}
		}

		/// <summary>
		/// 输出查询语句的子句行：换行并缩进
		/// </summary>
		private void WriteQueryClauseLine()
		{
			_writer.WriteLine();
			_writer.Write(this.Indentation);
			_writer.Write("\t");
			_newline = false;
		}

		/// <summary>
		/// 输出查询子句的数据源，无调用目标的LINQ扩展方法按扩展方法形式输出
		/// </summary>
		private void VisitQuerySource(ITreeNode source)
		{
			CallFuncNode call = source as CallFuncNode;
			if (call != null && call.Target == null
				&& call.Args != null && call.Args.Length > 0
				&& _LinqExtensionMethods.Contains(call.Name))
			{
				// 脚本中以函数形式调用的扩展方法：DefaultIfEmpty(a) => a.DefaultIfEmpty()
				Visit(call.Args[0]);
				_writer.Write(".");
				_writer.Write(call.Name);
				_writer.Write("(");
				for (int i = 1; i < call.Args.Length; i++)
				{
					if (i > 1) _writer.Write(", ");
					Visit(call.Args[i]);
				}
				_writer.Write(")");
				return;
			}
			Visit(source);
		}

		/// <summary>
		/// 输出查询语句 select 子句的内容，匿名类型使用单行输出
		/// </summary>
		private void WriteQuerySelectBody(ITreeNode body)
		{
			NewNode newNode = body as NewNode;
			if (newNode != null && string.IsNullOrEmpty(newNode.Name)
				&& newNode.ArrayDimension == 0
				&& newNode.InitProperties != null && newNode.InitProperties.Count > 0)
			{
				// 匿名类型：new { a.Name, b.Age }
				_writer.Write("new { ");
				for (int i = 0; i < newNode.InitProperties.Count; i++)
				{
					if (i > 0) _writer.Write(", ");
					WriteQuerySelectProperty(newNode.InitProperties[i]);
				}
				_writer.Write(" }");
				return;
			}
			Visit(body);
		}

		/// <summary>
		/// 输出查询语句 select 子句中匿名类型的成员
		/// </summary>
		private void WriteQuerySelectProperty(ITreeNode property)
		{
			OperatorNode operatorNode = property as OperatorNode;
			if (operatorNode != null)
			{
				if (operatorNode.Name == "=" && operatorNode.Left is VariableNode leftVar)
				{
					// Name = value
					_writer.Write(leftVar.Name);
					_writer.Write(" = ");
					Visit(operatorNode.Right);
					return;
				}
				if ((operatorNode.Name == "." || operatorNode.Name == "?.")
					&& operatorNode.Right is VariableNode rightVar)
				{
					// obj.Name
					Visit(operatorNode);
					return;
				}
			}
			Visit(property);
		}

		/// <summary>
		/// 不支持的查询语句结构，按方法语法输出
		/// </summary>
		private void VisitQueryMethodSyntax(QueryNode queryNode)
		{
			bool oldSanitize = _sanitizeIdentifiers;
			_sanitizeIdentifiers = true;
			try
			{
				Visit(queryNode.Source);
			}
			finally
			{
				_sanitizeIdentifiers = oldSanitize;
			}
		}

		/// <summary>
		/// 尝试将透明标识符（&lt;&gt;h__TransparentIdentifierN）还原为原始的变量名
		/// </summary>
		/// <param name="node">成员访问节点</param>
		/// <param name="varName">还原后的变量名</param>
		/// <param name="members">剩余的成员访问</param>
		/// <returns>还原成功返回true</returns>
		private bool TryResolveTransparentIdentifier(OperatorNode node, out string varName, out List<string> members)
		{
			varName = null;
			members = null;
			if (_transparentVars == null || _transparentVars.Count == 0) return false;
			// 收集成员访问路径
			var path = new List<string>();
			if (!CollectMemberPath(node, path)) return false;
			if (path.Count == 0) return false;
			// 根节点为透明标识符时才需要还原
			if (!_transparentVars.ContainsKey(path[0])) return false;
			// 逐层还原
			string scope = path[0];
			int index = 1;
			while (true)
			{
				if (index >= path.Count) return false;
				string next = path[index];
				if (!_transparentVars.TryGetValue(scope, out var scopeContents)) return false;
				if (!scopeContents.Contains(next)) return false;
				if (_transparentVars.ContainsKey(next))
				{
					// 透明标识符，继续向内层还原
					scope = next;
					index++;
					continue;
				}
				varName = next;
				index++;
				break;
			}
			// 透明标识符不是合法的C#标识符，需要替换
			varName = SanitizeIdentifier(varName);
			members = path.GetRange(index, path.Count - index);
			return true;
		}

		/// <summary>
		/// 收集成员访问的路径（按读取顺序），成员访问有左结合与右结合两种结构
		/// </summary>
		/// <param name="node">成员访问节点</param>
		/// <param name="path">成员路径</param>
		/// <returns>收集成功返回true</returns>
		private static bool CollectMemberPath(ITreeNode node, List<string> path)
		{
			VariableNode variableNode = node as VariableNode;
			if (variableNode != null)
			{
				path.Add(variableNode.Name);
				return true;
			}
			OperatorNode operatorNode = node as OperatorNode;
			if (operatorNode == null || operatorNode.Name != ".") return false;
			if (!CollectMemberPath(operatorNode.Left, path)) return false;
			return CollectMemberPath(operatorNode.Right, path);
		}

		/// <summary>
		/// 标识符中的透明标识符前缀（&lt;&gt;）不是合法的C#标识符，需要替换
		/// </summary>
		private static string SanitizeIdentifier(string name)
		{
			if (name == null) return null;
			return name.StartsWith("<>") ? "___" + name.Substring(2) : name;
		}

		protected virtual void VisitBreakNode(BreakNode breakNode)
		{
			_writer.WriteLine("break;");
			_newline = true;
		}

		protected virtual void VisitCallFuncNode(CallFuncNode callFuncNode)
		{
			if (callFuncNode.Name == "[:]")
			{
				Visit(callFuncNode.Args[0]);
				_writer.Write("[");
				Visit(callFuncNode.Args[1]);
				_writer.Write("..");
				Visit(callFuncNode.Args[2]);
				_writer.Write("]");
				return;
			}
			// 调用目标：obj.func()
			if (callFuncNode.Target is ITreeNode targetNode)
			{
				Visit(targetNode);
				_writer.Write(".");
			}
			if (!string.IsNullOrEmpty(callFuncNode.Name))
			{
				_writer.Write(callFuncNode.Name);
			}
			else if (callFuncNode.Method is MethodInfo mi)
			{
				_writer.Write(mi.Name);
			}
			else
			{
				throw new Exception($"unknow method '{callFuncNode.Method}'");
			}
			_writer.Write("(");
			if (callFuncNode.Args != null)
			{
				for (int i = 0; i < callFuncNode.Args.Length; i++)
				{
					if (i > 0) _writer.Write(", ");
					Visit(callFuncNode.Args[i]);
				}
			}
			_writer.Write(")");
		}

		/// <summary>
		/// 判断是否为匿名函数（lambda）
		/// </summary>
		private static bool IsAnonymousFunc(DefineFuncNode defineFuncNode)
		{
			return string.IsNullOrEmpty(defineFuncNode.Name) || defineFuncNode.Name == "_";
		}

		/// <summary>
		/// 输出匿名函数（lambda）：a => a.Created
		/// </summary>
		private void VisitLambda(DefineFuncNode defineFuncNode)
		{
			// 参数列表
			if (defineFuncNode.Args != null && defineFuncNode.Args.Length > 0)
			{
				// 单个未指定类型的参数：a => ...
				if (defineFuncNode.Args.Length == 1 && string.IsNullOrEmpty(defineFuncNode.Args[0].Type))
				{
					_writer.Write(defineFuncNode.Args[0].Name);
				}
				else
				{
					_writer.Write("(");
					for (int i = 0; i < defineFuncNode.Args.Length; i++)
					{
						if (i > 0) _writer.Write(", ");
						var arg = defineFuncNode.Args[i];
						var argType = arg.SystemType ?? _generator.Context.EvalType(arg.Type);
						if (argType != null)
						{
							_writer.Write(GenerateTypes.GetTypeName(argType));
						}
						else if (!string.IsNullOrEmpty(arg.Type))
						{
							_writer.Write(arg.Type);
						}
						else
						{
							_writer.Write("object");
						}
						_writer.Write(" ");
						_writer.Write(arg.Name);
					}
					_writer.Write(")");
				}
			}
			else
			{
				_writer.Write("()");
			}
			_writer.Write(" => ");
			// 函数体
			bool oldNewline = _newline;
			_newline = false;
			if (defineFuncNode.Body is OperatorNode operatorNode && operatorNode.Name == ";")
			{
				// 语句块函数体
				_writer.WriteLine("{");
				this.Indentation += "\t";
				_newline = true;
				Visit(defineFuncNode.Body);
				if (!_newline)
				{
					_writer.WriteLine(";");
					_newline = true;
				}
				this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
				_writer.Write(this.Indentation);
				_writer.Write("}");
				_newline = false;
			}
			else if (defineFuncNode.Body is ReturnNode returnNode && returnNode.Body != null)
			{
				// return 表达式：=> expr
				Visit(returnNode.Body);
			}
			else
			{
				Visit(defineFuncNode.Body);
			}
			_newline = oldNewline;
		}

		protected virtual void VisitDefineFuncNode(DefineFuncNode defineFuncNode)
		{
			// 函数签名
			if (!_method_writed)
			{
				// 尚未输出入口方法，此时函数为类成员方法，需要访问修饰符
				_writer.Write("protected ");
			}
			_writer.Write(GenerateTypes.GetTypeName(GetFuncReturnType(defineFuncNode)));
			_writer.Write(" ");
			_writer.Write(defineFuncNode.Name);
			_writer.Write("(");
			if (defineFuncNode.Args != null && defineFuncNode.Args.Length > 0)
			{
				for (int i = 0; i < defineFuncNode.Args.Length; i++)
				{
					if (i > 0) _writer.Write(", ");
					var arg = defineFuncNode.Args[i];
					var argType = arg.SystemType ?? _generator.Context.EvalType(arg.Type);
					if (argType != null)
					{
						_writer.Write(GenerateTypes.GetTypeName(argType));
					}
					else if (string.IsNullOrEmpty(arg.Type))
					{
						_writer.Write("object");
					}
					else
					{
						_writer.Write(arg.Type);
					}
					_writer.Write(" ");
					_writer.Write(arg.Name);
				}
			}
			_writer.WriteLine(")");
			// 函数体
			_writer.Write(this.Indentation);
			_writer.WriteLine("{");
			this.Indentation += "\t";
			_newline = true;
			WriteFuncBody(defineFuncNode.Body);
			// 还原缩进，函数定义结束后后续代码继续按原缩进输出
			this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
			_writer.Write(this.Indentation);
			_writer.WriteLine("}");
			_newline = true;
		}

		protected virtual void VisitForeachNode(ForeachNode foreachNode)
		{
			// foreach (变量 in 集合)
			_writer.Write("foreach (");
			// 循环变量
			if (foreachNode.VarDefine != null)
			{
				WriteForeachVar(foreachNode.VarDefine);
			}
			else if (foreachNode.VarDefines != null && foreachNode.VarDefines.Count > 0)
			{
				// 多个变量：var (k, v)
				_writer.Write("var (");
				for (int i = 0; i < foreachNode.VarDefines.Count; i++)
				{
					if (i > 0) _writer.Write(", ");
					_writer.Write(foreachNode.VarDefines[i].Name);
				}
				_writer.Write(")");
			}
			_writer.Write(" in ");
			// 集合
			if (foreachNode.Collection != null)
			{
				Visit(foreachNode.Collection);
			}
			_writer.Write(")");
			// 循环体
			WriteLoopBody(foreachNode.Body);
			_newline = true;
		}

		/// <summary>
		/// 输出 foreach 语句的循环变量
		/// </summary>
		private void WriteForeachVar(DefineVarNode varDefine)
		{
			if (string.IsNullOrEmpty(varDefine.Type) || varDefine.Type == "var")
			{
				// var 声明
				_writer.Write("var ");
			}
			else
			{
				_writer.Write(GetTypeName(varDefine.Type));
				_writer.Write(" ");
			}
			_writer.Write(varDefine.Name);
		}

		protected virtual void VisitForIntNode(ForIntNode forIntNode)
		{
			// for (初始化语句; 循环条件; 步长)
			_writer.Write("for (");
			// 初始化语句
			if (forIntNode.Var is DefineVarNode defineVarNode)
			{
				// 循环变量在循环内定义
				if (string.IsNullOrEmpty(defineVarNode.Type))
				{
					// var 声明
					_writer.Write("var ");
				}
				else
				{
					_writer.Write(GenerateTypes.GetTypeName(defineVarNode.EvalType(_generator.Context)));
					_writer.Write(" ");
				}
				_writer.Write(defineVarNode.Name);
			}
			else if (forIntNode.Var != null)
			{
				_writer.Write(forIntNode.Var.Name);
			}
			_writer.Write(" = ");
			_writer.Write(forIntNode.Start);
			_writer.Write("; ");
			// 循环条件
			if (forIntNode.Var != null)
			{
				_writer.Write(forIntNode.Var.Name);
			}
			_writer.Write(" ");
			if (forIntNode.Step > 0)
			{
				_writer.Write(forIntNode.IncludeEnd ? "<=" : "<");
			}
			else
			{
				_writer.Write(forIntNode.IncludeEnd ? ">=" : ">");
			}
			_writer.Write(" ");
			// 循环结束值
			if (forIntNode.EndVar != null)
			{
				_writer.Write(forIntNode.EndVar.Name);
			}
			else
			{
				_writer.Write(forIntNode.End);
			}
			_writer.Write("; ");
			// 步长
			if (forIntNode.Var != null)
			{
				_writer.Write(forIntNode.Var.Name);
			}
			if (forIntNode.Step == 1)
			{
				_writer.Write("++");
			}
			else if (forIntNode.Step == -1)
			{
				_writer.Write("--");
			}
			else if (forIntNode.Step > 0)
			{
				_writer.Write(" += ");
				_writer.Write(forIntNode.Step);
			}
			else
			{
				_writer.Write(" -= ");
				_writer.Write(-forIntNode.Step);
			}
			_writer.Write(")");
			// 循环体
			WriteLoopBody(forIntNode.Body);
			_newline = true;
		}

		/// <summary>
		/// 输出循环体
		/// </summary>
		private void WriteLoopBody(ITreeNode body)
		{
			if (body is TreeBuilder treeBuilder)
			{
				// 语句块
				_writer.WriteLine();
				_newline = true;
				WriteStatementBlock(treeBuilder.Root);
				return;
			}
			if (body == null)
			{
				// 空语句块
				_writer.WriteLine();
				_newline = true;
				WriteStatementBlock(null);
				return;
			}
			// 无花括号的语句
			_writer.Write(" ");
			Visit(body);
			if (!_newline)
			{
				// 语句没有结束符
				_writer.WriteLine(";");
				_newline = true;
			}
		}

		/// <summary>
		/// 输出 do...while 的循环体，循环体结束后不换行，以便输出 while (条件);
		/// </summary>
		private void WriteDoWhileBody(ITreeNode body)
		{
			if (body is TreeBuilder treeBuilder)
			{
				// 语句块
				_writer.WriteLine();
				_newline = true;
				WriteStatementBlock(treeBuilder.Root, false);
				return;
			}
			if (body == null)
			{
				// 空语句块
				_writer.WriteLine();
				_newline = true;
				WriteStatementBlock(null, false);
				return;
			}
			// 无花括号的语句
			_writer.Write(" ");
			Visit(body);
			if (!_newline)
			{
				// 语句没有结束符
				_writer.Write(";");
				_newline = false;
			}
		}

		protected virtual void VisitForNode(ForNode forNode)
		{
			// for (初始化语句; 循环条件; 后置语句)
			_writer.Write("for (");
			// 初始化语句
			if (forNode.Init != null)
			{
				Visit(forNode.Init);
			}
			_writer.Write("; ");
			// 循环条件
			if (forNode.Condition != null)
			{
				Visit(forNode.Condition);
			}
			_writer.Write("; ");
			// 后置语句
			WriteForPost(forNode.Post);
			_writer.Write(")");
			// 循环体
			WriteLoopBody(forNode.Body);
			_newline = true;
		}

		/// <summary>
		/// 输出 for 语句的后置语句，多条后置语句以 ',' 分隔
		/// </summary>
		private void WriteForPost(ITreeNode post)
		{
			if (post == null) return;
			if (post is MultiNode multiNode)
			{
				if (multiNode.Nodes == null) return;
				for (int i = 0; i < multiNode.Nodes.Count; i++)
				{
					if (i > 0) _writer.Write(", ");
					Visit(multiNode.Nodes[i]);
				}
				return;
			}
			Visit(post);
		}

		protected virtual void VisitWhileNode(WhileNode whileNode)
		{
			if (whileNode.IsDoWhile)
			{
				// do { ... } while (条件);
				_writer.Write("do");
				WriteDoWhileBody(whileNode.Body);
				_writer.Write(" while (");
				if (whileNode.Condition != null)
				{
					Visit(whileNode.Condition);
				}
				_writer.WriteLine(");");
				_newline = true;
				return;
			}
			// while (条件)
			_writer.Write("while (");
			if (whileNode.Condition != null)
			{
				Visit(whileNode.Condition);
			}
			_writer.Write(")");
			// 循环体
			WriteLoopBody(whileNode.Body);
			_newline = true;
		}

		protected virtual void VisitIfNode(IfNode ifNode)
		{
			// if (条件)
			_writer.Write("if (");
			if (ifNode.Condition != null)
			{
				Visit(ifNode.Condition);
			}
			_writer.Write(")");
			// if 语句块
			WriteBranchBody(ifNode.Body);
			// else 语句块
			if (ifNode.Else != null)
			{
				if (ifNode.Else is IfNode elseIfNode)
				{
					// else if
					WriteIndentation();
					_writer.Write("else ");
					_newline = false;
					VisitIfNode(elseIfNode);
				}
				else
				{
					WriteIndentation();
					_writer.Write("else");
					WriteBranchBody(ifNode.Else);
				}
			}
			_newline = true;
		}

		/// <summary>
		/// 输出 if/else 分支的语句
		/// </summary>
		private void WriteBranchBody(ITreeNode body)
		{
			if (body == null)
			{
				// 空语句
				_writer.WriteLine(";");
				_newline = true;
				return;
			}
			if (body is BlockNode)
			{
				// 语句块
				_writer.WriteLine();
				_newline = true;
				Visit(body);
				return;
			}
			// 无花括号的语句
			_writer.Write(" ");
			Visit(body);
			if (!_newline)
			{
				// 语句没有结束符
				_writer.WriteLine(";");
				_newline = true;
			}
		}

		/// <summary>
		/// 输出缩进符
		/// </summary>
		private void WriteIndentation()
		{
			if (_newline)
			{
				_newline = false;
				_writer.Write(this.Indentation);
			}
		}

		protected virtual void VisitNewNode(NewNode newNode)
		{
			_writer.Write("new ");
			// 匿名类型：new { Name = value }
			if (string.IsNullOrEmpty(newNode.Name) && newNode.ArrayDimension == 0)
			{
				WriteNewInitProperties(newNode.InitProperties);
				return;
			}
			if (newNode.ArrayDimension > 0)
			{
				// 数组：new int[] { 1, 2 }、new int[4]、new int[4] { 1, 2 }
				if (!string.IsNullOrEmpty(newNode.Name))
				{
					_writer.Write(GetNewTypeName(newNode));
				}
				if (newNode.Args != null && newNode.Args.Count > 0)
				{
					// 数组长度
					_writer.Write("[");
					Visit(newNode.Args[0]);
					_writer.Write("]");
				}
				else
				{
					_writer.Write("[]");
				}
				WriteNewInitProperties(newNode.InitProperties);
				return;
			}
			// 普通类型：new List<int>() { 1, 2 }
			_writer.Write(GetNewTypeName(newNode));
			_writer.Write("(");
			if (newNode.Args != null)
			{
				for (int i = 0; i < newNode.Args.Count; i++)
				{
					if (i > 0) _writer.Write(", ");
					Visit(newNode.Args[i]);
				}
			}
			_writer.Write(")");
			WriteNewInitProperties(newNode.InitProperties);
		}

		/// <summary>
		/// 输出 new 表达式的初始化列表
		/// </summary>
		private void WriteNewInitProperties(IList<ITreeNode> initProperties)
		{
			if (initProperties == null || initProperties.Count == 0) return;
			if (IsObjectInitializer(initProperties))
			{
				// 对象初始化列表：每个属性占一行
				WriteNewObjectInitializer(initProperties);
				return;
			}
			// 集合初始化列表：{ 1, 2, 3 }
			_writer.Write(" { ");
			for (int i = 0; i < initProperties.Count; i++)
			{
				if (i > 0) _writer.Write(", ");
				WriteInitProperty(initProperties[i]);
			}
			_writer.Write(" }");
		}

		/// <summary>
		/// 判断初始化列表是否为对象初始化列表（存在属性赋值）
		/// </summary>
		private static bool IsObjectInitializer(IList<ITreeNode> initProperties)
		{
			foreach (var initProperty in initProperties)
			{
				if (initProperty is OperatorNode operatorNode
					&& (operatorNode.Name == "=" || operatorNode.Name == "." || operatorNode.Name == "?."))
				{
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// 输出对象初始化列表，每个属性占一行
		/// </summary>
		private void WriteNewObjectInitializer(IList<ITreeNode> initProperties)
		{
			_writer.WriteLine();
			_writer.Write(this.Indentation);
			_writer.WriteLine("{");
			this.Indentation += "\t";
			for (int i = 0; i < initProperties.Count; i++)
			{
				_writer.Write(this.Indentation);
				WriteInitProperty(initProperties[i]);
				if (i < initProperties.Count - 1)
				{
					_writer.Write(",");
				}
				_writer.WriteLine();
			}
			// 还原缩进，初始化列表结束后后续代码继续按原缩进输出
			this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
			_writer.Write(this.Indentation);
			_writer.Write("}");
			// 结束符由外层语句输出
			_newline = false;
		}

		/// <summary>
		/// 输出 new 表达式中的一项初始化内容
		/// </summary>
		private void WriteInitProperty(ITreeNode initProperty)
		{
			if (initProperty is OperatorNode operatorNode)
			{
				if (operatorNode.Name == "=" && operatorNode.Left is VariableNode leftVar)
				{
					// 属性初始化：Name = value
					_writer.Write(leftVar.Name);
					_writer.Write(" = ");
					Visit(operatorNode.Right);
					return;
				}
				if ((operatorNode.Name == "." || operatorNode.Name == "?.")
					&& operatorNode.Right is VariableNode rightVar)
				{
					// 成员访问初始化：Name = obj.Name
					_writer.Write(rightVar.Name);
					_writer.Write(" = ");
					Visit(operatorNode);
					return;
				}
				Visit(operatorNode);
				return;
			}
			if (initProperty is VariableNode varNode)
			{
				// 匿名类型成员：Name = Name
				_writer.Write(varNode.Name);
				_writer.Write(" = ");
				_writer.Write(varNode.Name);
				return;
			}
			Visit(initProperty);
		}

		/// <summary>
		/// 获取 new 表达式的类型名
		/// </summary>
		private string GetNewTypeName(NewNode newNode)
		{
			if (newNode.GenericTypes == null || newNode.GenericTypes.Count == 0)
			{
				return GetTypeName(newNode.Name);
			}
			var sb = new StringBuilder(newNode.Name);
			sb.Append('<');
			for (int i = 0; i < newNode.GenericTypes.Count; i++)
			{
				if (i > 0) sb.Append(", ");
				sb.Append(GetTypeName(newNode.GenericTypes[i]));
			}
			sb.Append('>');
			return sb.ToString();
		}

		/// <summary>
		/// 获取类型名，无法识别的类型使用原始名称
		/// </summary>
		private string GetTypeName(string typeName)
		{
			if (string.IsNullOrEmpty(typeName)) return typeName;
			var type = _generator.Context.EvalType(typeName);
			if (type != null && !type.IsGenericTypeDefinition)
			{
				return GenerateTypes.GetTypeName(type);
			}
			return typeName;
		}

		protected virtual void VisitReturnNode(ReturnNode returnNode)
		{
			_writer.Write("return");
			if (returnNode.Body != null)
			{
				_writer.Write(" ");
				_newline = false;
				Visit(returnNode.Body);
			}
			_writer.WriteLine(";");
			_newline = true;
		}

		protected virtual void VisitContinueNode(ContinueNode continueNode)
		{
			_writer.WriteLine("continue;");
			_newline = true;
		}

		/// <summary>
		/// 获取语句链中最后一条语句
		/// </summary>
		private static ITreeNode GetLastStatement(ITreeNode node)
		{
			while (true)
			{
				if (node is OperatorNode operatorNode && operatorNode.Name == ";")
				{
					if (operatorNode.Right != null)
					{
						node = operatorNode.Right;
						continue;
					}
					if (operatorNode.Left != null)
					{
						node = operatorNode.Left;
						continue;
					}
				}
				return node;
			}
		}

		/// <summary>
		/// 获取脚本的最后一条语句，包含末尾语句块中的语句
		/// </summary>
		private static ITreeNode GetDeepLastStatement(ITreeNode node)
		{
			ITreeNode last = GetLastStatement(node);
			while (last is BlockNode block && block.Block != null)
			{
				last = GetLastStatement(block.Block);
			}
			return last;
		}

		/// <summary>
		/// 判断是否为可以作为返回值的表达式语句
		/// </summary>
		private static bool IsReturnExpression(ITreeNode node)
		{
			if (node == null) return false;
			// return 语句、函数定义、语句块均不作为返回值
			if (node is ReturnNode) return false;
			if (node is DefineFuncNode) return false;
			if (node is BlockNode) return false;
			if (node is OperatorNode operatorNode)
			{
				// 语句链
				if (operatorNode.Name == ";") return false;
				// 变量定义语句：int a = 10;
				if (operatorNode.Left is DefineVarNode) return false;
				return true;
			}
			return node is VariableNode || node is ObjectNode || node is CallFuncNode;
		}

		/// <summary>
		/// 判断语句是否需要输出结束符
		/// </summary>
		private static bool NeedStatementEnd(ITreeNode statement)
		{
			if (statement == null) return false;
			// 语句块、函数定义、if 语句以 '}' 结束
			if (statement is BlockNode) return false;
			if (statement is DefineFuncNode) return false;
			// try 语句以 '}' 结束
			if (statement is TryNode) return false;
			if (statement is IfNode) return false;
			if (statement is ForIntNode) return false;
			if (statement is ForNode) return false;
			if (statement is WhileNode) return false;
			if (statement is ForeachNode) return false;
			// return、break、continue 语句自带结束符
			if (statement is ReturnNode) return false;
			if (statement is BreakNode) return false;
			if (statement is ContinueNode) return false;
			// throw 语句自带结束符
			if (statement is ThrowNode) return false;
			return true;
		}

		/// <summary>
		/// 获取函数的返回类型
		/// </summary>
		private Type GetFuncReturnType(DefineFuncNode defineFuncNode)
		{
			if (defineFuncNode.ReturnSystemType != null) return defineFuncNode.ReturnSystemType;
			if (!string.IsNullOrEmpty(defineFuncNode.ReturnType))
			{
				var type = _generator.Context.EvalType(defineFuncNode.ReturnType);
				if (type != null) return type;
			}
			return typeof(object);
		}

		/// <summary>
		/// 输出函数体
		/// </summary>
		private void WriteFuncBody(ITreeNode body)
		{
			if (body == null) return;
			ITreeNode oldReturnExpression = _returnExpression;
			try
			{
				if (body is ReturnNode)
				{
					// 函数体为 return 语句：语句自带结束符
					Visit(body);
					return;
				}
				if (body is OperatorNode operatorNode && operatorNode.Name == ";")
				{
					// 语句块：最后一条语句为表达式时，作为返回值
					ITreeNode lastStatement = GetLastStatement(body);
					ITreeNode lastExpression = GetDeepLastStatement(body);
					if (IsReturnExpression(lastExpression))
					{
						_returnExpression = lastExpression;
					}
					Visit(body);
					if (NeedStatementEnd(lastStatement))
					{
						_writer.WriteLine(";");
					}
					return;
				}
				// 表达式函数体：int add(int x, int y) => x + y;
				_writer.Write(this.Indentation);
				_writer.Write("return ");
				_newline = false;
				Visit(body);
				_writer.WriteLine(";");
			}
			finally
			{
				_returnExpression = oldReturnExpression;
			}
		}
		
		private void WriteMethodStart()
		{
			if (_generator.IsTemplate)
			{
				/*
				public string Render(XXX model) 
				{
					var output = new Template.StringBuilderOutput();
					Render(model, output);
					return output.ToString();
				}
				*/
				_writer.Write(this.Indentation);
				_writer.Write("public string ");
				_writer.Write(_generator.MethodName);
				_writer.Write("(");
				int i = 0;
				foreach (var item in _generator.MethodParameters)
				{
					if (item.Key == Template.DefaultOptions.OutputVar) continue;
					if (i > 0) _writer.Write(", ");
					_writer.Write(GenerateTypes.GetTypeName(item.Value.Type));
					_writer.Write(" ");
					_writer.Write(item.Key);
					i++;
				}
				_writer.WriteLine(")");
				_writer.Write(this.Indentation);
				_writer.WriteLine("{");
				_writer.Write(this.Indentation);
				_writer.WriteLine("\tvar output = new System.IO.StringWriter();");
				_writer.Write(this.Indentation);
				_writer.Write("\tRender(");
				_writer.Write(Template.DefaultOptions.ModelVar);
				_writer.Write(", output");
				foreach (var item in _generator.MethodParameters)
				{
					if (item.Key == Template.DefaultOptions.OutputVar) continue;
					if (item.Key == Template.DefaultOptions.ModelVar) continue;
					_writer.Write(", ");
					_writer.Write(item.Key);
				}
				_writer.WriteLine(");");
				_writer.Write(this.Indentation);
				_writer.WriteLine("\treturn output.ToString();");
				_writer.Write(this.Indentation);
				_writer.WriteLine("}");
				_writer.WriteLine();

				/*
				public void Render(XXX model, string outputPath) 
				{
					Render(model, new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8));
				}
				*/
				_writer.Write(this.Indentation);
				_writer.Write("public void ");
				_writer.Write(_generator.MethodName);
				_writer.Write("(");
				i = 0;
				foreach (var item in _generator.MethodParameters)
				{
					if (i > 0) _writer.Write(", ");
					if (item.Key == Template.DefaultOptions.OutputVar)
					{
						_writer.Write("string outputPath");
					}
					else
					{
						_writer.Write(GenerateTypes.GetTypeName(item.Value.Type));
						_writer.Write(" ");
						_writer.Write(item.Key);
					}
					i++;
				}
				_writer.WriteLine(")");
				_writer.Write(this.Indentation);
				_writer.WriteLine("{");
				_writer.Write(this.Indentation);
				_writer.WriteLine("\tusing (var output = new System.IO.StreamWriter(outputPath, false, System.Text.Encoding.UTF8))");
				_writer.Write(this.Indentation);
				_writer.WriteLine("\t{");
				_writer.Write(this.Indentation);
				_writer.Write("\t\tRender(");
				_writer.Write(Template.DefaultOptions.ModelVar);
				_writer.Write(", output");
				foreach (var item in _generator.MethodParameters)
				{
					if (item.Key == Template.DefaultOptions.OutputVar) continue;
					if (item.Key == Template.DefaultOptions.ModelVar) continue;
					_writer.Write(", ");
					_writer.Write(item.Key);
				}
				_writer.WriteLine(");");
				_writer.Write(this.Indentation);
				_writer.WriteLine("\t}");
				_writer.Write(this.Indentation);
				_writer.WriteLine("}");
				_writer.WriteLine();
			}

			_method_writed = true;
			_writer.Write(this.Indentation);
			_writer.Write("public virtual ");
			if (_generator.IsMethodReturnVoid())
			{
				_writer.Write("void");
			}
			else
			{
				_writer.Write(GenerateTypes.GetTypeName(_generator.MethodReturnType));
			}
			_writer.Write(" ");
			_writer.Write(_generator.MethodName);
			_writer.Write("(");
			WriteMethodParameters();
			_writer.WriteLine(")");
			_writer.Write(this.Indentation);
			_writer.WriteLine("{");
			this.Indentation += "\t";
			bool hasAssign = false;
			// 参数赋值给类的字段
			if (_generator.MethodParameters != null && _generator.MethodParameters.Count > 0)
			{
				hasAssign = true;
				foreach (var item in _generator.MethodParameters)
				{
					WriteMethodParameterAssign(item.Key);
				}
			}
			// 输出_ContextNodes列表：this.Variable = (Type)this.Context.EvalVar("Variable");
			if (_generator.ContextVariables != null && _generator.ContextVariables.Count > 0)
			{
				hasAssign = true;
				_writer.Write(this.Indentation);
				_writer.WriteLine("if (this.Context != null)");
				_writer.Write(this.Indentation);
				_writer.WriteLine("{");
				this.Indentation += "\t";
				foreach (var item in _generator.ContextVariables)
				{
					WriteContextVariableAssign(item.Key, GenerateTypes.GetTypeName(item.Value.Type));
				}
				this.Indentation = this.Indentation.Substring(0, this.Indentation.Length - 1);
				_writer.Write(this.Indentation);
				_writer.WriteLine("}");
			}
			if (hasAssign) _writer.WriteLine();
		}

		/// <summary>
		/// 输出字段赋值：this.Variable = Variable;
		/// </summary>
		private void WriteMethodParameterAssign(string name)
		{
			_writer.Write(this.Indentation);
			_writer.Write("this.");
			_writer.Write(name);
			_writer.Write(" = ");
			_writer.Write(name);
			_writer.WriteLine(";");
		}

		private void WriteContextVariableAssign(string name, string type)
		{
			// this.Context.TryGetValue("xxx", out var __xxx___);
			_writer.Write(this.Indentation);
			_writer.Write("if (this.Context.TryGetValue(\"");
			_writer.Write(name);
			_writer.Write("\", out var __");
			_writer.Write(name);
			_writer.WriteLine("__))");
			_writer.Write(this.Indentation);
			_writer.WriteLine("{");
			// this.xxx = (ttt)__xxx__;
			_writer.Write(this.Indentation);
			_writer.Write("\t");
			_writer.Write("this.");
			_writer.Write(name);
			_writer.Write(" = ");
			_writer.Write("(");
			_writer.Write(type);
			_writer.Write(")__");
			_writer.Write(name);
			_writer.WriteLine("__;");
			_writer.Write(this.Indentation);
			_writer.WriteLine("}");
		}

		/// <summary>
		/// 输出入口方法的参数列表
		/// </summary>
		private void WriteMethodParameters()
		{
			if (_generator.MethodParameters == null || _generator.MethodParameters.Count == 0) return;
			int i = 0;
			foreach (var item in _generator.MethodParameters)
			{
				if (i > 0) _writer.Write(", ");
				_writer.Write(GenerateTypes.GetTypeName(item.Value.Type));
				_writer.Write(" ");
				_writer.Write(item.Key);
				i++;
			}
		}

		/// <summary>
		/// LINQ 查询语句的子句
		/// </summary>
		private class QueryClauseInfo
		{
			/// <summary>
			/// 子句类型：from、where、select、orderby、thenby、groupby、join
			/// </summary>
			public string Kind { get; set; }
			/// <summary>
			/// 变量名（from、join 子句）
			/// </summary>
			public string VarName { get; set; }
			/// <summary>
			/// 数据源（from、join 子句）
			/// </summary>
			public ITreeNode Source { get; set; }
			/// <summary>
			/// 表达式（where、select、orderby、groupby 子句）
			/// </summary>
			public ITreeNode Body { get; set; }
			/// <summary>
			/// 分组元素（groupby 子句）
			/// </summary>
			public ITreeNode Element { get; set; }
			/// <summary>
			/// 连接键（join 子句）
			/// </summary>
			public ITreeNode Key1 { get; set; }
			/// <summary>
			/// 连接键（join 子句）
			/// </summary>
			public ITreeNode Key2 { get; set; }
			/// <summary>
			/// 是否降序（orderby、thenby 子句）
			/// </summary>
			public bool Descending { get; set; }
			/// <summary>
			/// 子句所在作用域的变量名
			/// </summary>
			public string ScopeVar { get; set; }
			/// <summary>
			/// 分组变量名（groupby 子句）
			/// </summary>
			public string IntoName { get; set; }
		}

		/// <summary>
		/// LINQ 查询语句解析器：将查询节点的方法调用链还原为查询语句的子句
		/// </summary>
		private class QueryParser
		{
			private readonly List<QueryClauseInfo> _Clauses = new List<QueryClauseInfo>();
			private readonly Dictionary<string, List<string>> _TransparentVars = new Dictionary<string, List<string>>();
			/// <summary>
			/// 待绑定的透明标识符内容
			/// </summary>
			private List<string> _PendingTransparentVars;

			/// <summary>
			/// 数据源
			/// </summary>
			public ITreeNode Source { get; private set; }
			/// <summary>
			/// 第一个 from 子句的变量名
			/// </summary>
			public string FirstVarName { get; private set; }
			/// <summary>
			/// 透明标识符与其包含的变量
			/// </summary>
			public Dictionary<string, List<string>> TransparentVars => _TransparentVars;

			public bool TryParse(QueryNode queryNode)
			{
				if (queryNode.Source == null) return false;
				if (!ParseNode(queryNode.Source)) return false;
				// 第一个 from 子句的变量名为最内层子句所在作用域的变量
				FirstVarName = _Clauses.Count > 0 ? _Clauses[0].ScopeVar : queryNode.CurrentVarName;
				if (string.IsNullOrEmpty(FirstVarName)) return false;
				// 分组子句的分组变量名为其后一个子句所在作用域的变量
				for (int i = 0; i < _Clauses.Count; i++)
				{
					if (_Clauses[i].Kind != "groupby") continue;
					if (i + 1 < _Clauses.Count)
					{
						_Clauses[i].IntoName = _Clauses[i + 1].ScopeVar;
					}
				}
				// 没有 select 子句时补充 select 子句
				if (GetClause("select") == null)
				{
					var group = GetClause("groupby");
					string varName = FirstVarName;
					if (group != null)
					{
						varName = string.IsNullOrEmpty(group.IntoName) ? group.ScopeVar : group.IntoName;
					}
					_Clauses.Add(new QueryClauseInfo { Kind = "select", VarName = varName });
				}
				return true;
			}

			/// <summary>
			/// 按C#查询语法的顺序输出子句：from/join（保持源码顺序）、where、orderby、groupby、select
			/// </summary>
			public List<QueryClauseInfo> GetOrderedClauses()
			{
				var result = new List<QueryClauseInfo>();
				// from、join 子句可以交错，保持源码顺序
				foreach (var clause in _Clauses)
				{
					if (clause.Kind == "from" || clause.Kind == "join") result.Add(clause);
				}
				result.AddRange(GetClauses("where"));
				result.AddRange(GetClauses("orderby"));
				result.AddRange(GetClauses("thenby"));
				result.AddRange(GetClauses("groupby"));
				result.AddRange(GetClauses("select"));
				return result;
			}

			private List<QueryClauseInfo> GetClauses(string kind)
			{
				var result = new List<QueryClauseInfo>();
				foreach (var clause in _Clauses)
				{
					if (clause.Kind == kind) result.Add(clause);
				}
				return result;
			}

			private QueryClauseInfo GetClause(string kind)
			{
				foreach (var clause in _Clauses)
				{
					if (clause.Kind == kind) return clause;
				}
				return null;
			}

			private bool ParseNode(ITreeNode node)
			{
				CallFuncNode call = node as CallFuncNode;
				if (call == null || call.Target != null || call.Args == null)
				{
					// 数据源
					Source = node;
					return true;
				}
				switch (call.Name)
				{
					case "Where":
					case "Select":
						{
							DefineFuncNode lambda = GetLambda(call, 1);
							if (lambda == null)
							{
								Source = node;
								return true;
							}
							if (!ParseNode(call.Args[0])) return false;
							AddClause(new QueryClauseInfo
							{
								Kind = call.Name == "Where" ? "where" : "select",
								Body = lambda.Body,
								ScopeVar = GetScopeVar(lambda)
							});
							return true;
						}
					case "OrderBy":
					case "OrderByDescending":
					case "ThenBy":
					case "ThenByDescending":
						{
							DefineFuncNode lambda = GetLambda(call, 1);
							if (lambda == null)
							{
								Source = node;
								return true;
							}
							if (!ParseNode(call.Args[0])) return false;
							AddClause(new QueryClauseInfo
							{
								Kind = call.Name.StartsWith("ThenBy") ? "thenby" : "orderby",
								Body = lambda.Body,
								Descending = call.Name.EndsWith("Descending"),
								ScopeVar = GetScopeVar(lambda)
							});
							return true;
						}
					case "GroupBy":
						{
							DefineFuncNode keyLambda = GetLambda(call, 1);
							if (keyLambda == null)
							{
								Source = node;
								return true;
							}
							if (!ParseNode(call.Args[0])) return false;
							DefineFuncNode elementLambda = call.Args.Length > 2 ? GetLambda(call, 2) : null;
							AddClause(new QueryClauseInfo
							{
								Kind = "groupby",
								Body = keyLambda.Body,
								Element = elementLambda == null ? null : elementLambda.Body,
								ScopeVar = GetScopeVar(keyLambda)
							});
							return true;
						}
					case "Join":
					case "GroupJoin":
						{
							if (call.Args.Length < 5) return false;
							DefineFuncNode key1 = GetLambda(call, 2);
							DefineFuncNode key2 = GetLambda(call, 3);
							DefineFuncNode result = GetLambda(call, 4);
							if (key1 == null || key2 == null || result == null) return false;
							if (!ParseNode(call.Args[0])) return false;
							// 分组连接（GroupJoin）的结果选择器的第二个参数为分组变量名
							string intoName = null;
							if (call.Name == "GroupJoin")
							{
								intoName = GetSecondArgName(result);
								if (string.IsNullOrEmpty(intoName)) return false;
								// 内部生成的名称（如 &lt;&gt;b）不是合法的C#标识符，需要替换
								intoName = intoName.Replace("<>", "___");
							}
							AddClause(new QueryClauseInfo
							{
								Kind = "join",
								VarName = GetScopeVar(key2),
								Source = call.Args[1],
								Key1 = key1.Body,
								Key2 = key2.Body,
								ScopeVar = GetScopeVar(key1),
								IntoName = intoName
							});
							BindTransparentVars(result);
							return true;
						}
					case "SelectMany":
						{
							if (call.Args.Length < 3) return false;
							DefineFuncNode collection = GetLambda(call, 1);
							DefineFuncNode result = GetLambda(call, 2);
							if (collection == null || result == null) return false;
							if (!ParseNode(call.Args[0])) return false;
							AddClause(new QueryClauseInfo
							{
								Kind = "from",
								VarName = GetSecondArgName(result),
								Source = collection.Body,
								ScopeVar = GetScopeVar(collection)
							});
							BindTransparentVars(result);
							return true;
						}
					default:
						if (IsQueryClauseCall(call))
						{
							// 查询结构中不支持的调用
							return false;
						}
						Source = node;
						return true;
				}
			}

			/// <summary>
			/// 判断是否为查询语句的调用（查询语句中的调用没有调用目标）
			/// </summary>
			private static bool IsQueryClauseCall(CallFuncNode call)
			{
				if (call.Args.Length > 1 && call.Args[1] is DefineFuncNode) return true;
				if (call.Args.Length > 2 && call.Args[2] is DefineFuncNode) return true;
				return false;
			}

			private void AddClause(QueryClauseInfo clause)
			{
				_Clauses.Add(clause);
				// 绑定透明标识符
				if (_PendingTransparentVars != null
					&& !string.IsNullOrEmpty(clause.ScopeVar)
					&& clause.ScopeVar.StartsWith("<>"))
				{
					_TransparentVars[clause.ScopeVar] = _PendingTransparentVars;
					_PendingTransparentVars = null;
				}
			}

			/// <summary>
			/// 记录待绑定的透明标识符内容，其变量名为结果选择器（匿名类型）的成员
			/// </summary>
			private void BindTransparentVars(DefineFuncNode result)
			{
				if (result.Args == null || result.Args.Length < 2) return;
				_PendingTransparentVars = new List<string> { result.Args[0].Name, result.Args[1].Name };
			}

			private static DefineFuncNode GetLambda(CallFuncNode call, int index)
			{
				if (call.Args == null || index >= call.Args.Length) return null;
				return call.Args[index] as DefineFuncNode;
			}

			private static string GetScopeVar(DefineFuncNode lambda)
			{
				if (lambda.Args == null || lambda.Args.Length == 0) return null;
				return lambda.Args[0].Name;
			}

			private static string GetSecondArgName(DefineFuncNode lambda)
			{
				if (lambda.Args == null || lambda.Args.Length < 2) return null;
				return lambda.Args[1].Name;
			}
		}
	}
}
