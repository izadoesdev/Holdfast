using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;

namespace Siltline
{
    // A title card and the view to put back after the last checked frame.
    internal sealed class BattleResume
    {
        internal District Map;
        internal ShortWar.Opening War;
        internal MatchRules Rules;
        internal int Tick, Score, OpponentScore, Seed;
        internal int Minute => Tick / LanSession.MinuteTicks;
        internal int[] TownOwners;
        internal Vector2 Focus;
        internal float Span, Bearing, Remainder;
        internal int[][] Groups;
        // Taken over from a replay, to try another way. Such a battle is never written down.
        internal bool Branched;
        // All of the above as it stands in the file, then the packets.
        internal byte[] Header;
        internal (int tick,byte[] data)[] History;

        internal void Write(BinaryWriter w)
        {
            // Local films keep their opening even after the player starts another war.
            if (War!=null)
            {
                w.Write(byte.MaxValue);
                w.Write(Newtonsoft.Json.JsonConvert.SerializeObject(War));
            }
            w.Write(Header);
            foreach (var entry in History) { w.Write(entry.data.Length); w.Write(entry.data); }
        }
    }

    internal sealed partial class LanSession
    {
        const int GroupSets=10;
        // The recording of a battle taken over from a replay.
        internal bool Branched;

        // A local desk has no peers. Commit still records the intent before applying it.
        internal void Record(Skirmish match)
        {
            game=match;
            Map=game.Map.Layout.Id;
            Rules=game.Rules;
            Seed=game.MatchSeed;
            Guest=rejoining=false;
            seats[0]=new LanSeat { Name="Player",Side=1 };
        }

        internal Receipt SoloOrder(BattleOrder order) => Commit(order,0);

        internal BattleResume Capture(Vector2 focus,float span,float bearing,float remainder,
            List<Group> selected,List<Group>[] groups)
        {
            if (history.Count==0 || history[^1].tick!=game.Ticks || (Packet)history[^1].data[0]!=Packet.Frame)
                SendFrame(true);
            return Snapshot(focus,span,bearing,remainder,selected,groups,history.ToArray());
        }

        // The battle as far as this desk has replayed it, to fight on from. Later orders are left out, and a
        // checked frame of this moment closes it. The replay itself is not touched.
        internal BattleResume Branch(Vector2 focus,float span,float bearing)
        {
            var packets=history.GetRange(0,history.Count-pending.Count);
            Begin(Packet.Frame,game.Ticks).Bit(true);
            output.Hash(game.LanFingerprint());
            packets.Add((game.Ticks,Payload.ToArray()));
            var branch=Snapshot(focus,span,bearing,0,null,new List<Group>[GroupSets-1],packets.ToArray());
            branch.Branched=true;
            return branch;
        }

        BattleResume Snapshot(Vector2 focus,float span,float bearing,float remainder,
            List<Group> selected,List<Group>[] groups,(int tick,byte[] data)[] packets)
        {
            var owners=new int[game.Towns.Count];
            for (int i=0;i<owners.Length;i++) owners[i]=MatchRules.IndexOf(game.Towns[i].Owner)+1;
            var ids=new int[groups.Length+1][];
            for (int i=0;i<ids.Length;i++)
            {
                var members=i==0 ? selected : groups[i-1];
                ids[i]=members==null ? Array.Empty<int>() : new int[members.Count];
                for (int j=0;j<ids[i].Length;j++) ids[i][j]=members[j].Id;
            }
            var save=new BattleResume {
                Map=Map, Rules=Rules, Seed=Seed, Tick=game.Ticks,
                Score=game.OwnScore, OpponentScore=game.FoeScore, TownOwners=owners,
                Focus=focus, Span=span, Bearing=bearing, Remainder=remainder, Groups=ids,
                History=packets
            };
            Header(output.Write(),save);
            save.Header=Payload.ToArray();
            return save;
        }

        // This battle as it stood before its first step, with everything that was set up until then.
        internal BattleResume Opening(Vector2 focus,float span,float bearing)
        {
            var groups=new int[GroupSets][];
            Array.Fill(groups,Array.Empty<int>());
            return new BattleResume {
                Map=Map, Rules=Rules, Seed=Seed, Focus=focus, Span=span, Bearing=bearing, Groups=groups, Branched=Branched,
                History=history.FindAll(static entry=>entry.tick==0).ToArray()
            };
        }

        // False when another version saved it.
        bool Header(Wire w,BattleResume save)
        {
            Check(w.Byte((byte)Packet.Setup)==(byte)Packet.Setup);
            if (!SameBuild(w)) return false;
            (save.Map,save.Rules)=Settings(w,save.Map,save.Rules);
            save.Seed=w.Int(save.Seed);
            save.Score=w.Int(save.Score);
            save.OpponentScore=w.Int(save.OpponentScore);
            save.TownOwners=w.Ints(save.TownOwners);
            save.Focus=w.Point(save.Focus);
            save.Span=w.Float(save.Span);
            save.Bearing=w.Float(save.Bearing);
            save.Remainder=w.Float(save.Remainder);
            save.Groups??=new int[GroupSets][];
            Check(w.Int(save.Groups.Length)==GroupSets);
            for (int i=0;i<GroupSets;i++) save.Groups[i]=w.Ints(save.Groups[i]);
            return true;
        }

        internal BattleResume ReadBattle(Wire r)
        {
            var save=new BattleResume();
            if (!Header(r,save)) return null;
            // A solo recording has one human commander, even in a four-army battle.
            Check(save.Rules.AiMask==(1<<save.Rules.TeamCount)-2 && save.Span>0 &&
                save.Remainder>=0 && save.Remainder<Skirmish.Step && float.IsFinite(save.Focus.sqrMagnitude));
            foreach (int owner in save.TownOwners) Check((uint)owner<=save.Rules.TeamCount);
            var packets=new List<(int tick,byte[] data)>();
            while (r.Left>0)
            {
                byte[] packet=r.Reader.ReadBytes(r.Int(min:5,max:r.Left-sizeof(int)));
                var entry=input.Read(packet);
                var type=(Packet)entry.Byte();
                save.Tick=entry.Int(min:save.Tick);
                Check(type==Packet.Commit || type==Packet.Frame && packet.Length==10 && entry.Bit());
                packets.Add((save.Tick,packet));
            }
            Check(packets.Count!=0 && (Packet)packets[^1].data[0]==Packet.Frame);
            save.History=packets.ToArray();
            return save;
        }

        internal void Replay(BattleResume save,Skirmish match)
        {
            Record(match);
            Guest=rejoining=true;
            lastSent=save.Tick;
            foreach (var entry in save.History)
            {
                pending.Enqueue(entry);
                queuedBytes+=entry.data.Length;
            }
            history.AddRange(save.History);
        }

        internal bool CaughtUp(BattleResume save,bool finished=false)
        {
            Check(Guest && game!=null && (game.Winner==0 || finished && game.Ticks==save.Tick));
            if (HasUpdates) return false;
            Check((game.Winner!=0)==finished && game.Ticks==save.Tick && game.OwnScore==save.Score && game.FoeScore==save.OpponentScore);
            foreach (var members in save.Groups)
                foreach (int id in members) Check((uint)id<game.OwnGroups.Count);
            Guest=rejoining=false;
            return true;
        }
    }

    // Only immutable packets cross threads. A deletion follows any write already in flight.
    internal sealed class BattleFile
    {
        readonly string path;
        Task writes=Task.CompletedTask;
        internal BattleResume Open { get; private set; }
        internal const string Unwritten="Couldn't save the battle. Check free disk space.";
        // Set by the writing thread when a battle didn't reach the disk, cleared by the next write that does.
        volatile bool failed;
        internal bool Failed => failed;
        string problem;
        internal string Problem => failed ? Unwritten : problem;

        internal BattleFile(string path,LanSession reader)
        {
            this.path=path;
            // An interrupted replacement leaves only this sibling behind.
            Queue(()=>File.Delete(path+".tmp"));
            if (!File.Exists(path)) return;
            try
            {
                var bytes=File.ReadAllBytes(path);
                int end=bytes.Length-32;
                using var hash=SHA256.Create();
                if (end<=0 || !bytes.AsSpan(end).SequenceEqual(hash.ComputeHash(bytes,0,end))) throw new InvalidDataException();
                int start=0;
                ShortWar.Opening opening=null;
                if (bytes[0]==byte.MaxValue)
                {
                    using var r=new BinaryReader(new MemoryStream(bytes,1,end-1));
                    opening=Newtonsoft.Json.JsonConvert.DeserializeObject<ShortWar.Opening>(r.ReadString());
                    if (opening?.Valid!=true) throw new InvalidDataException();
                    start=1+(int)r.BaseStream.Position;
                }
                Open=reader.ReadBattle(new Wire().Read(bytes.AsSpan(start,end-start)));
                if (Open!=null) Open.War=opening;
                if (Open==null) problem="This battle was saved by another version of the game.";
            }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException or InvalidDataException or EndOfStreamException or FormatException or ArgumentException) { Discard(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        internal void Forget() => Write(null);

        // Gone because it can't be used, and the title says so.
        internal void Discard()
        {
            Forget();
            problem="Your saved battle couldn't be restored and was removed.";
        }

        internal void Write(BattleResume snapshot)
        {
            Open=snapshot;
            problem=null;
            Queue(battle:snapshot!=null,operation:() =>
            {
                string temp=path+".tmp";
                if (snapshot==null) { File.Delete(path); return; }
                using var bytes=new MemoryStream();
                using var w=new BinaryWriter(bytes);
                snapshot.Write(w);
                using var hash=SHA256.Create();
                w.Write(hash.ComputeHash(bytes.GetBuffer(),0,(int)bytes.Length));
                using (var stream=File.Create(temp))
                {
                    bytes.WriteTo(stream);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            });
        }

        void Queue(System.Action operation,bool battle=false)
        {
            writes=writes.ContinueWith(_ =>
            {
                try { operation(); failed=false; }
                catch (IOException) { failed|=battle; }
                catch (UnauthorizedAccessException) { failed|=battle; }
            },TaskScheduler.Default);
        }

        internal void Flush() => writes.GetAwaiter().GetResult();
    }
}
