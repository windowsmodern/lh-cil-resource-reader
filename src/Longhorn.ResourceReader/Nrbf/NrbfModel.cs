using System;
using System.Collections.Generic;

namespace Longhorn.ResourceReader.Nrbf
{
    internal enum NrbfBinaryType
    {
        Primitive = 0,
        String = 1,
        Object = 2,
        SystemClass = 3,
        Class = 4,
        ObjectArray = 5,
        StringArray = 6,
        PrimitiveArray = 7
    }

    internal enum NrbfPrimitiveType
    {
        Boolean = 1,
        Byte = 2,
        Char = 3,
        Decimal = 5,
        Double = 6,
        Int16 = 7,
        Int32 = 8,
        Int64 = 9,
        SByte = 10,
        Single = 11,
        TimeSpan = 12,
        DateTime = 13,
        UInt16 = 14,
        UInt32 = 15,
        UInt64 = 16,
        Null = 17,
        String = 18
    }

    internal sealed class NrbfClass
    {
        public int Id;
        public string Name;
        public List<string> MemberNames = new List<string>();
        public List<object> Values = new List<object>();
        public NrbfBinaryType[] MemberTypes;
        public object[] AdditionalInfo;

        public object GetValue(string memberName)
        {
            int index = MemberNames.IndexOf(memberName);
            return index < 0 || index >= Values.Count ? null : Values[index];
        }
    }

    internal sealed class NrbfArray
    {
        public int Id;
        public NrbfPrimitiveType PrimitiveType;
        public List<object> Values = new List<object>();

        public byte[] AsBytes()
        {
            if (PrimitiveType != NrbfPrimitiveType.Byte) return null;
            var bytes = new byte[Values.Count];
            for (int i = 0; i < Values.Count; i++)
            {
                object value = Values[i];
                if (!(value is byte)) return null;
                bytes[i] = (byte)value;
            }
            return bytes;
        }
    }

    internal sealed class NrbfReference
    {
        public int Id;
        public NrbfReference(int id) { Id = id; }
    }
}
