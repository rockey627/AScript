using AScript;
using AScript.Generation.TokenHandlers;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AScriptToolkit
{
	[CodeGeneratorRegistration(typeof(A3FileGenerator), nameof(A3FileGenerator), "{FAE04EC1-301F-11D3-BF4B-00C04F79EFBC}")]
	public class A3FileGenerator : IVsSingleFileGenerator
	{
		private string _extension;

		public int DefaultExtension(out string pbstrDefaultExtension)
		{
			pbstrDefaultExtension = _extension ?? ".txt";
			return 0;
		}

		public int Generate(string wszInputFilePath, string bstrInputFileContents, string wszDefaultNamespace, IntPtr[] rgbOutputFileContents, out uint pcbOutput, IVsGeneratorProgress pGenerateProgress)
		{
			string result;
			try
			{
				var usings = new HashSet<string>();
				var parameters = new Dictionary<string, object>();
				var template = new Template(bstrInputFileContents);
				template.Options.BaseDirectory = Path.GetDirectoryName(wszInputFilePath);
				template.Context.AddTokenHandler("using", new GenerateUsingTokenHandler(usings));
				template.Context.AddTokenHandler("context", new GenerateContextTokenHandler(null));
				template.Context.AddTokenHandler("parameter", new GenerateParameterTokenHandler(parameters));
				template.Context.GetTypeFunc = typeName =>
				{
					if (typeName.Contains("."))
					{
						return Type.GetType(typeName);
					}
					// 从wszInputFilePath文件所在项目检索类型
					return null;
				};
				result = template.Render(null);
				if (parameters.TryGetValue("extension", out var extObj))
				{
					_extension = ((string)extObj)?.Trim().Trim('"', '\'');
				}
			}
			catch (Exception ex)
			{
				result = ex.ToString();
			}
			var codeBuffer = Encoding.UTF8.GetBytes(result);
			rgbOutputFileContents[0] = Marshal.AllocCoTaskMem(codeBuffer.Length);
			Marshal.Copy(codeBuffer, 0, rgbOutputFileContents[0], codeBuffer.Length);
			pcbOutput = (uint)codeBuffer.Length;
			return 0;
		}
	}
}
