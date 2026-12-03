using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Longhorn.ResourceReader.Nrbf
{
    internal sealed class NrbfDocument
    {
        public object Root;
        public IDictionary<int, object> Objects = new Dictionary<int, object>();

        public object Resolve(object value)
        {
            var reference = value as NrbfReference;
            if (reference == null) return value;
            object resolved;
            return Objects.TryGetValue(reference.Id, out resolved) ? resolved : null;
        }
    }

    /// <summary>
    /// A small, non-executing MS-NRBF reader. It only needs to recover the
    /// MemoryStream objects stored by .NET 1.x .resources files; no type is
    /// instantiated and no BinaryFormatter code runs.
    /// </summary>
    internal sealed class NrbfReader
    {
        private const byte SerializedStreamHeader = 0;
        private const byte ClassWithId = 1;
        private const byte SystemClassWithMembers = 2;
        private const byte ClassWithMembers = 3;
        private const byte SystemClassWithMembersAndTypes = 4;
        private const byte ClassWithMembersAndTypes = 5;
        private const byte BinaryObjectString = 6;
        private const byte BinaryArray = 7;
        private const byte MemberPrimitiveTyped = 8;
        private const byte MemberReference = 9;
        private const byte ObjectNull = 10;
        private const byte MessageEnd = 11;
        private const byte BinaryLibrary = 12;
        private const byte ObjectNullMultiple256 = 13;
        private const byte ObjectNullMultiple = 14;
        private const byte ArraySinglePrimitive = 15;
        private const byte ArraySingleObject = 16;
        private const byte ArraySingleString = 17;

        private readonly BinaryReader _reader;
        private readonly NrbfDocument _document = new NrbfDocument();
        private readonly Dictionary<int, NrbfClass> _classById = new Dictionary<int, NrbfClass>();
        private int _rootId;
        private bool _hasRootId;

        private NrbfReader(byte[] data, int offset)
        {
            if (offset < 0 || offset >= data.Length)
                throw new ArgumentOutOfRangeException("offset");
            _reader = new BinaryReader(new MemoryStream(data, offset, data.Length - offset, false), Encoding.UTF8);
        }

        public static NrbfDocument Read(byte[] data, int offset)
        {
            var reader = new NrbfReader(data, offset);
            reader.Parse();
            if (reader._document.Root == null && reader._hasRootId)
            {
                object root;
                if (reader._document.Objects.TryGetValue(reader._rootId, out root)) reader._document.Root = root;
            }
            return reader._document;
        }

        private void Parse()
        {
            while (_reader.BaseStream.Position < _reader.BaseStream.Length)
            {
                byte record = _reader.ReadByte();
                switch (record)
                {
                    case SerializedStreamHeader:
                        _rootId = _reader.ReadInt32();
                        _hasRootId = true;
                        _reader.ReadInt32(); // header id
                        _reader.ReadInt32(); // major
                        _reader.ReadInt32(); // minor
                        break;
                    case MessageEnd:
                        return;
                    case BinaryLibrary:
                        _reader.ReadInt32();
                        ReadString();
                        break;
                    case BinaryObjectString:
                    {
                        int id = _reader.ReadInt32();
                        string value = ReadString();
                        _document.Objects[id] = value;
                        if (IsRoot(id)) _document.Root = value;
                        break;
                    }
                    case MemberReference:
                        _reader.ReadInt32();
                        break;
                    case ObjectNull:
                        break;
                    case ObjectNullMultiple256:
                        _reader.ReadByte();
                        break;
                    case ObjectNullMultiple:
                        _reader.ReadInt32();
                        break;
                    case MemberPrimitiveTyped:
                        ReadPrimitive((NrbfPrimitiveType)_reader.ReadByte());
                        break;
                    case ArraySinglePrimitive:
                    {
                        NrbfArray array = ReadArraySinglePrimitive();
                        _document.Objects[array.Id] = array;
                        if (IsRoot(array.Id)) _document.Root = array;
                        break;
                    }
                    case ArraySingleObject:
                    {
                        NrbfArray array = ReadArraySingleObject();
                        _document.Objects[array.Id] = array;
                        if (IsRoot(array.Id)) _document.Root = array;
                        break;
                    }
                    case ArraySingleString:
                    {
                        NrbfArray array = ReadArraySingleString();
                        _document.Objects[array.Id] = array;
                        if (IsRoot(array.Id)) _document.Root = array;
                        break;
                    }
                    case BinaryArray:
                        ReadBinaryArray();
                        break;
                    case SystemClassWithMembers:
                    case ClassWithMembers:
                    case SystemClassWithMembersAndTypes:
                    case ClassWithMembersAndTypes:
                    case ClassWithId:
                    {
                        NrbfClass cls = ReadClass(record);
                        _document.Objects[cls.Id] = cls;
                        _classById[cls.Id] = cls;
                        if (IsRoot(cls.Id)) _document.Root = cls;
                        break;
                    }
                    default:
                        throw new InvalidDataException("Unsupported NRBF record 0x" + record.ToString("x2") + ".");
                }
            }
        }

        private bool IsRoot(int id)
        {
            return _hasRootId && id == _rootId;
        }

        private NrbfClass ReadClass(byte record)
        {
            if (record == ClassWithId)
            {
                int id = _reader.ReadInt32();
                int metadataId = _reader.ReadInt32();
                NrbfClass baseClass;
                if (!_classById.TryGetValue(metadataId, out baseClass))
                    throw new InvalidDataException("ClassWithId references unknown metadata id " + metadataId + ".");

                var cls = new NrbfClass();
                cls.Id = id;
                cls.Name = baseClass.Name;
                cls.MemberNames.AddRange(baseClass.MemberNames);
                cls.MemberTypes = baseClass.MemberTypes;
                cls.AdditionalInfo = baseClass.AdditionalInfo;
                ReadValues(cls);
                return cls;
            }

            int objectId = _reader.ReadInt32();
            string name = ReadString();
            int memberCount = _reader.ReadInt32();
            if (memberCount < 0 || memberCount > 100000)
                throw new InvalidDataException("Invalid NRBF member count.");

            var result = new NrbfClass();
            result.Id = objectId;
            result.Name = name;
            for (int i = 0; i < memberCount; i++) result.MemberNames.Add(ReadString());

            if (record == SystemClassWithMembersAndTypes || record == ClassWithMembersAndTypes)
            {
                ReadMemberTypeInfo(result);
                if (record == ClassWithMembersAndTypes) _reader.ReadInt32(); // library id
            }
            else
            {
                result.MemberTypes = new NrbfBinaryType[memberCount];
                result.AdditionalInfo = new object[memberCount];
                for (int i = 0; i < memberCount; i++)
                {
                    result.MemberTypes[i] = NrbfBinaryType.Object;
                    result.AdditionalInfo[i] = null;
                }
                if (record == ClassWithMembers) _reader.ReadInt32(); // library id
            }

            ReadValues(result);
            return result;
        }

        private void ReadMemberTypeInfo(NrbfClass cls)
        {
            int count = cls.MemberNames.Count;
            var types = new NrbfBinaryType[count];
            var additional = new object[count];
            for (int i = 0; i < count; i++) types[i] = (NrbfBinaryType)_reader.ReadByte();
            for (int i = 0; i < count; i++)
            {
                switch (types[i])
                {
                    case NrbfBinaryType.Primitive:
                    case NrbfBinaryType.PrimitiveArray:
                        additional[i] = (NrbfPrimitiveType)_reader.ReadByte();
                        break;
                    case NrbfBinaryType.SystemClass:
                        additional[i] = ReadString();
                        break;
                    case NrbfBinaryType.Class:
                        additional[i] = new ClassTypeInfo(ReadString(), _reader.ReadInt32());
                        break;
                    default:
                        additional[i] = null;
                        break;
                }
            }
            cls.MemberTypes = types;
            cls.AdditionalInfo = additional;
        }

        private void ReadValues(NrbfClass cls)
        {
            for (int i = 0; i < cls.MemberNames.Count; i++)
            {
                cls.Values.Add(ReadValue(cls.MemberTypes[i], cls.AdditionalInfo[i]));
            }
        }

        private object ReadValue(NrbfBinaryType type, object additional)
        {
            switch (type)
            {
                case NrbfBinaryType.Primitive:
                    return ReadPrimitive((NrbfPrimitiveType)additional);
                case NrbfBinaryType.String:
                    return ReadString();
                case NrbfBinaryType.Object:
                    return ReadValueObject();
                case NrbfBinaryType.SystemClass:
                case NrbfBinaryType.Class:
                case NrbfBinaryType.ObjectArray:
                case NrbfBinaryType.StringArray:
                case NrbfBinaryType.PrimitiveArray:
                    return ReadValueObject();
                default:
                    throw new InvalidDataException("Unsupported NRBF member type " + type + ".");
            }
        }

        private object ReadValueObject()
        {
            byte record = _reader.ReadByte();
            switch (record)
            {
                case MemberReference:
                    return new NrbfReference(_reader.ReadInt32());
                case ObjectNull:
                    return null;
                case BinaryObjectString:
                {
                    int id = _reader.ReadInt32();
                    string value = ReadString();
                    _document.Objects[id] = value;
                    return value;
                }
                case MemberPrimitiveTyped:
                    return ReadPrimitive((NrbfPrimitiveType)_reader.ReadByte());
                case ArraySinglePrimitive:
                    return ReadArraySinglePrimitive();
                case ArraySingleObject:
                    return ReadArraySingleObject();
                case ArraySingleString:
                    return ReadArraySingleString();
                case BinaryArray:
                    return ReadBinaryArray();
                case SystemClassWithMembers:
                case ClassWithMembers:
                case SystemClassWithMembersAndTypes:
                case ClassWithMembersAndTypes:
                case ClassWithId:
                    return ReadClass(record);
                case ObjectNullMultiple256:
                    _reader.ReadByte();
                    return null;
                case ObjectNullMultiple:
                    _reader.ReadInt32();
                    return null;
                default:
                    throw new InvalidDataException("Unsupported NRBF value record 0x" + record.ToString("x2") + ".");
            }
        }

        private NrbfArray ReadArraySinglePrimitive()
        {
            var array = new NrbfArray();
            array.Id = _reader.ReadInt32();
            int length = _reader.ReadInt32();
            if (length < 0 || length > 100000000) throw new InvalidDataException("Invalid array length.");
            array.PrimitiveType = (NrbfPrimitiveType)_reader.ReadByte();
            for (int i = 0; i < length; i++) array.Values.Add(ReadPrimitive(array.PrimitiveType));
            return array;
        }

        private NrbfArray ReadArraySingleObject()
        {
            var array = new NrbfArray();
            array.Id = _reader.ReadInt32();
            int length = _reader.ReadInt32();
            if (length < 0 || length > 100000000) throw new InvalidDataException("Invalid array length.");
            for (int i = 0; i < length; i++) array.Values.Add(ReadValueObject());
            return array;
        }

        private NrbfArray ReadArraySingleString()
        {
            var array = new NrbfArray();
            array.Id = _reader.ReadInt32();
            int length = _reader.ReadInt32();
            if (length < 0 || length > 100000000) throw new InvalidDataException("Invalid array length.");
            for (int i = 0; i < length; i++) array.Values.Add(ReadString());
            return array;
        }

        private NrbfArray ReadBinaryArray()
        {
            var array = new NrbfArray();
            int arrayType = _reader.ReadByte();
            int rank = _reader.ReadInt32();
            if (rank < 0 || rank > 32) throw new InvalidDataException("Invalid array rank.");
            int total = 1;
            for (int i = 0; i < rank; i++)
            {
                int length = _reader.ReadInt32();
                if (length < 0) throw new InvalidDataException("Negative array length.");
                total = checked(total * length);
            }
            if (arrayType == 3 || arrayType == 4 || arrayType == 5)
            {
                for (int i = 0; i < rank; i++) _reader.ReadInt32();
            }

            var binaryType = (NrbfBinaryType)_reader.ReadByte();
            object additional = null;
            switch (binaryType)
            {
                case NrbfBinaryType.Primitive:
                case NrbfBinaryType.PrimitiveArray:
                    array.PrimitiveType = (NrbfPrimitiveType)_reader.ReadByte();
                    additional = array.PrimitiveType;
                    break;
                case NrbfBinaryType.SystemClass:
                    additional = ReadString();
                    break;
                case NrbfBinaryType.Class:
                    additional = new ClassTypeInfo(ReadString(), _reader.ReadInt32());
                    break;
            }

            for (int i = 0; i < total; i++)
            {
                switch (binaryType)
                {
                    case NrbfBinaryType.Primitive:
                        array.Values.Add(ReadPrimitive((NrbfPrimitiveType)additional));
                        break;
                    case NrbfBinaryType.String:
                        array.Values.Add(ReadString());
                        break;
                    default:
                        array.Values.Add(ReadValueObject());
                        break;
                }
            }
            return array;
        }

        private object ReadPrimitive(NrbfPrimitiveType type)
        {
            switch (type)
            {
                case NrbfPrimitiveType.Boolean: return _reader.ReadByte() != 0;
                case NrbfPrimitiveType.Byte: return _reader.ReadByte();
                case NrbfPrimitiveType.Char: return (char)_reader.ReadUInt16();
                case NrbfPrimitiveType.Decimal: return _reader.ReadBytes(16);
                case NrbfPrimitiveType.Double: return _reader.ReadDouble();
                case NrbfPrimitiveType.Int16: return _reader.ReadInt16();
                case NrbfPrimitiveType.Int32: return _reader.ReadInt32();
                case NrbfPrimitiveType.Int64: return _reader.ReadInt64();
                case NrbfPrimitiveType.SByte: return _reader.ReadSByte();
                case NrbfPrimitiveType.Single: return _reader.ReadSingle();
                case NrbfPrimitiveType.TimeSpan: return new TimeSpan(_reader.ReadInt64());
                case NrbfPrimitiveType.DateTime: return DateTime.FromBinary(_reader.ReadInt64());
                case NrbfPrimitiveType.UInt16: return _reader.ReadUInt16();
                case NrbfPrimitiveType.UInt32: return _reader.ReadUInt32();
                case NrbfPrimitiveType.UInt64: return _reader.ReadUInt64();
                case NrbfPrimitiveType.Null: return null;
                case NrbfPrimitiveType.String: return ReadString();
                default: throw new InvalidDataException("Unsupported primitive type " + type + ".");
            }
        }

        private string ReadString()
        {
            int length = 0;
            int shift = 0;
            while (true)
            {
                byte b = _reader.ReadByte();
                length |= (b & 0x7f) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 35) throw new InvalidDataException("Invalid NRBF string length.");
            }
            if (length < 0 || length > 256 * 1024 * 1024) throw new InvalidDataException("Invalid NRBF string length.");
            return Encoding.UTF8.GetString(_reader.ReadBytes(length));
        }

        private sealed class ClassTypeInfo
        {
            public readonly string TypeName;
            public readonly int LibraryId;
            public ClassTypeInfo(string typeName, int libraryId)
            {
                TypeName = typeName;
                LibraryId = libraryId;
            }
        }
    }
}
