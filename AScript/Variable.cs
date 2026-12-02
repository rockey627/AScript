using System;
using System.Runtime.CompilerServices;

namespace AScript
{
	public class Variable
	{
		private double? _number;
		private object _object;
		private Type _type;

		public Type Type => _type;
		public string Name { get; private set; }
		public int Modifier { get; set; }

		public Variable(string name)
		{
			this.Name = name;
		}
		public Variable(string name, object value, Type type) : this(name)
		{
			Set(value, type);
		}
		public Variable(string name, object value, Type type, int modifier) : this(name, value, type)
		{
			this.Modifier = modifier;
		}

		public void ThrowIfReadOnly()
		{
			Modifiers.ThrowIfReadOnly(this.Name, this.Modifier);
		}

		public Variable Set(object value, Type type)
		{
			_object = value;
			_type = type ?? value?.GetType() ?? typeof(object);
			_number = null;
			return this;
		}

		public Variable Set(object value, Type type, bool throwIfReadOnly)
		{
			if (throwIfReadOnly) ThrowIfReadOnly();
			return Set(value, type);
		}

		public Variable Set<T>(T value)
		{
			if (typeof(T) == typeof(object))
			{
				return Set((object)value, null);
			}
			_type = typeof(T);
			switch (Type.GetTypeCode(_type))
			{
				case TypeCode.Boolean:
					_object = null;
					_number = Unsafe.As<T, bool>(ref value) ? 1 : 0;
					break;
				case TypeCode.Byte:
					_object = null;
					_number = Unsafe.As<T, byte>(ref value);
					break;
				case TypeCode.Char:
					_object = null;
					_number = Unsafe.As<T, char>(ref value);
					break;
				case TypeCode.DateTime:
					_object = value;
					_number = null;
					break;
				case TypeCode.DBNull:
					_object = value;
					_number = null;
					break;
				case TypeCode.Decimal:
					_object = null;
					_number = (double)Unsafe.As<T, decimal>(ref value);
					break;
				case TypeCode.Double:
					_object = null;
					_number = Unsafe.As<T, double>(ref value);
					break;
				case TypeCode.Empty:
					_object = null;
					_number = null;
					break;
				case TypeCode.Int16:
					_object = null;
					_number = Unsafe.As<T, short>(ref value);
					break;
				case TypeCode.Int32:
					_object = null;
					_number = Unsafe.As<T, int>(ref value);
					break;
				case TypeCode.Int64:
					_object = null;
					_number = Unsafe.As<T, long>(ref value);
					break;
				case TypeCode.Object:
					_object = value;
					_number = null;
					break;
				case TypeCode.SByte:
					_object = null;
					_number = Unsafe.As<T, sbyte>(ref value);
					break;
				case TypeCode.Single:
					_object = null;
					_number = Unsafe.As<T, float>(ref value);
					break;
				case TypeCode.String:
					_object = value;
					_number = null;
					break;
				case TypeCode.UInt16:
					_object = null;
					_number = Unsafe.As<T, ushort>(ref value);
					break;
				case TypeCode.UInt32:
					_object = null;
					_number = Unsafe.As<T, uint>(ref value);
					break;
				case TypeCode.UInt64:
					_object = null;
					_number = Unsafe.As<T, ulong>(ref value);
					break;
			}
			return this;
		}

		public Variable Set<T>(T value, bool throwIfReadOnly)
		{
			if (throwIfReadOnly) ThrowIfReadOnly();
			return Set<T>(value);
		}

		public Variable SetModifier(int modifier)
		{
			this.Modifier = modifier;
			return this;
		}

		public object Get()
		{
			if (_object == null && _number.HasValue)
			{
				switch (Type.GetTypeCode(_type))
				{
					case TypeCode.Boolean:
						_object = GetBool();
						break;
					case TypeCode.Byte:
						_object = GetByte();
						break;
					case TypeCode.Char:
						_object = GetChar();
						break;
					case TypeCode.DateTime:
						break;
					case TypeCode.DBNull:
						break;
					case TypeCode.Decimal:
						_object = GetDecimal();
						break;
					case TypeCode.Double:
						_object = GetDouble();
						break;
					case TypeCode.Empty:
						break;
					case TypeCode.Int16:
						_object = GetShort();
						break;
					case TypeCode.Int32:
						_object = GetInt();
						break;
					case TypeCode.Int64:
						_object = GetLong();
						break;
					case TypeCode.Object:
						break;
					case TypeCode.SByte:
						_object = GetSByte();
						break;
					case TypeCode.Single:
						_object = GetFloat();
						break;
					case TypeCode.String:
						break;
					case TypeCode.UInt16:
						_object = GetUShort();
						break;
					case TypeCode.UInt32:
						_object = GetUInt();
						break;
					case TypeCode.UInt64:
						_object = GetULong();
						break;
					default:
						break;
				}
			}
			return _object;
		}

		public T Get<T>()
		{
			switch (Type.GetTypeCode(typeof(T)))
			{
				case TypeCode.Boolean:
					var valueBool = GetBool();
					return Unsafe.As<bool, T>(ref valueBool);
				case TypeCode.Byte:
					var valueByte = GetByte();
					return Unsafe.As<byte, T>(ref valueByte);
				case TypeCode.SByte:
					var valueSByte = GetSByte();
					return Unsafe.As<sbyte, T>(ref valueSByte);
				case TypeCode.Char:
					var valueChar = GetChar();
					return Unsafe.As<char, T>(ref valueChar);
				case TypeCode.Int16:
					var valueInt16 = GetShort();
					return Unsafe.As<short, T>(ref valueInt16);
				case TypeCode.Int32:
					var valueInt32 = GetInt();
					return Unsafe.As<int, T>(ref valueInt32);
				case TypeCode.Int64:
					var valueInt64 = GetLong();
					return Unsafe.As<long, T>(ref valueInt64);
				case TypeCode.UInt16:
					var valueUInt16 = GetUShort();
					return Unsafe.As<ushort, T>(ref valueUInt16);
				case TypeCode.UInt32:
					var valueUInt32 = GetUInt();
					return Unsafe.As<uint, T>(ref valueUInt32);
				case TypeCode.UInt64:
					var valueUInt64 = GetULong();
					return Unsafe.As<ulong, T>(ref valueUInt64);
				case TypeCode.Single:
					var valueSingle = GetFloat();
					return Unsafe.As<float, T>(ref valueSingle);
				case TypeCode.Double:
					var valueDouble = GetDouble();
					return Unsafe.As<double, T>(ref valueDouble);
				case TypeCode.Decimal:
					var valueDecimal = GetDecimal();
					return Unsafe.As<decimal, T>(ref valueDecimal);
				case TypeCode.DateTime:
					var valueDateTime = GetDateTime();
					return Unsafe.As<DateTime, T>(ref valueDateTime);
				case TypeCode.String:
					var valueString = GetString();
					return Unsafe.As<string, T>(ref valueString);
				default:
					return (T)Get();
			}
		}

		public bool GetBool()
		{
			return _number.HasValue ? _number.Value != 0 : Convert.ToBoolean(_object);
		}

		public byte GetByte()
		{
			return _number.HasValue ? (byte)_number.Value : Convert.ToByte(_object);
		}

		public sbyte GetSByte()
		{
			return _number.HasValue ? (sbyte)_number.Value : Convert.ToSByte(_object);
		}

		public char GetChar()
		{
			return _number.HasValue ? (char)_number.Value : Convert.ToChar(_object);
		}

		public DateTime GetDateTime()
		{
			return (DateTime)_object;
		}

		public decimal GetDecimal()
		{
			return _number.HasValue ? (decimal)_number.Value : Convert.ToDecimal(_object);
		}

		public double GetDouble()
		{
			return _number.HasValue ? _number.Value : Convert.ToDouble(_object);
		}

		public float GetFloat()
		{
			return _number.HasValue ? (float)_number.Value : Convert.ToSingle(_object);
		}

		public int GetInt()
		{
			return _number.HasValue ? (int)_number.Value : Convert.ToInt32(_object);
		}

		public long GetLong()
		{
			return _number.HasValue ? (long)_number.Value : Convert.ToInt64(_object);
		}

		public short GetShort()
		{
			return _number.HasValue ? (short)_number.Value : Convert.ToInt16(_object);
		}

		public string GetString()
		{
			return _object?.ToString();
		}

		public uint GetUInt()
		{
			return _number.HasValue ? (uint)_number.Value : Convert.ToUInt32(_object);
		}

		public ulong GetULong()
		{
			return _number.HasValue ? (ulong)_number.Value : Convert.ToUInt64(_object);
		}

		public ushort GetUShort()
		{
			return _number.HasValue ? (ushort)_number.Value : Convert.ToUInt16(_object);
		}
	}
}
