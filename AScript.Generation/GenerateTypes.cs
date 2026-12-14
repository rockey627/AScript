using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

namespace AScript.Generation
{
	public class GenerateTypes
	{
		public static readonly ConcurrentDictionary<Type, string> TypeNameDict = new ConcurrentDictionary<Type, string>
		{
			[typeof(object)] = "object",
			[typeof(bool)] = "bool",
			[typeof(int)] = "int",
			[typeof(uint)] = "uint",
			[typeof(long)] = "long",
			[typeof(ulong)] = "ulong",
			[typeof(string)] = "string",
			[typeof(char)] = "char",
			[typeof(byte)] = "byte",
			[typeof(sbyte)] = "sbyte",
			[typeof(short)] = "short",
			[typeof(ushort)] = "ushort",
			[typeof(decimal)] = "decimal",
			[typeof(float)] = "float",
			[typeof(double)] = "double",
			[typeof(IList<>)] = "IList",
			[typeof(List<>)] = "List",
			[typeof(IDictionary<,>)] = "IDictionary",
			[typeof(Dictionary<,>)] = "Dictionary"
		};

		public static string GetTypeName(Type type)
		{
			if (TypeNameDict.TryGetValue(type, out var name))
			{
				return name;
			}
			if (type.IsArray)
			{
				string itemName = GetTypeName(type.GetElementType());
				string arrName = $"{itemName}[]";
				TypeNameDict[type] = arrName;
				return arrName;
			}
			if (type.IsGenericType)
			{
				var sb = new StringBuilder();
				var genType = type.GetGenericTypeDefinition();
				if (TypeNameDict.TryGetValue(genType, out var genTypeName))
				{
					sb.Append(genTypeName);
				}
				else
				{
					sb.Append(genType.Namespace);
					sb.Append('.');
					sb.Append(genType.Name);
				}
				sb.Append('<');
				var argTypes = type.GetGenericArguments();
				for (int i = 0; i < argTypes.Length; i++)
				{
					if (i > 0) sb.Append(", ");
					sb.Append(GetTypeName(argTypes[i]));
				}
				sb.Append('>');
				var genTypeFullName = sb.ToString();
				TypeNameDict[type] = genTypeFullName;
				return genTypeFullName;
			}
			return type.FullName;
		}

		public static string GetTypeName(object type)
		{
			if (type is string s) return s;
			if (type is Type t) return GetTypeName(t);
			throw new Exception($"unknow type {type}");
		}
	}
}
