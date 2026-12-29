using System;
using System.IO;
using UnityEngine;

namespace Siltline
{
    // A packet or a saved battle. The same line writes a field and reads it back, and says what it may hold:
    // writing passes the given value on, reading returns the one that came and refuses any other.
    internal sealed class Wire
    {
        readonly MemoryStream stream=new();
        readonly BinaryWriter writer;
        internal readonly BinaryReader Reader;
        internal bool Reading { get; private set; }
        internal int Left => (int)(stream.Length-stream.Position);
        internal ReadOnlySpan<byte> Bytes => stream.GetBuffer().AsSpan(0,(int)stream.Length);

        internal Wire()
        {
            writer=new BinaryWriter(stream);
            Reader=new BinaryReader(stream);
        }

        internal Wire Write()
        {
            Reading=false;
            stream.SetLength(0);
            return this;
        }

        internal Wire Read(ReadOnlySpan<byte> packet)
        {
            Write();
            stream.Write(packet);
            stream.Position=0;
            Reading=true;
            return this;
        }

        internal static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException();
        }

        internal void End() => Check(Left==0);
        // Nothing may follow this field.
        internal T Last<T>(T value)
        {
            End();
            return value;
        }

        internal int Int(int value=0,int min=int.MinValue,int max=int.MaxValue)
        {
            if (!Reading) { writer.Write(value); return value; }
            value=Reader.ReadInt32();
            Check(value>=min && value<=max);
            return value;
        }

        internal int Byte(int value=0,int max=byte.MaxValue)
        {
            if (!Reading) { writer.Write((byte)value); return value; }
            value=Reader.ReadByte();
            Check(value<=max);
            return value;
        }

        internal float Float(float value=0,float min=float.MinValue,float max=float.MaxValue)
        {
            if (!Reading) { writer.Write(value); return value; }
            value=Reader.ReadSingle();
            Check(value>=min && value<=max);
            return value;
        }

        internal Vector2 Point(Vector2 value=default) => new(Float(value.x),Float(value.y));

        internal bool Bit(bool value=false) => Byte(value ? 1 : 0,1)==1;

        internal int Side(int side=0)
        {
            side=(sbyte)Byte((byte)side);
            Check(!Reading || MatchRules.IndexOf(side)>=0);
            return side;
        }

        internal int[] Ints(int[] values=null)
        {
            int count=Int(values?.Length??0,0,Left/sizeof(int)-1);
            if (Reading) values=new int[count];
            for (int i=0;i<count;i++) values[i]=Int(values[i]);
            return values;
        }

        internal uint Hash(uint value=0) => (uint)Int((int)value);

        internal string Text(string value=null)
        {
            if (Reading) return Reader.ReadString();
            writer.Write(value);
            return value;
        }

        internal Guid Token(Guid value=default)
        {
            if (Reading) return new Guid(Reader.ReadBytes(16));
            writer.Write(value.ToByteArray());
            return value;
        }
    }
}
