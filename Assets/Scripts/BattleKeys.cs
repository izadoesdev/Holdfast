using System;
using UnityEngine.InputSystem;

namespace Siltline
{
    using OrderRow=FieldGame.OrderRow;

    // Save physical positions. The active keyboard supplies the legend on each cap.
    internal sealed class BattleKeys
    {
        const int Shift=512;
        static readonly OrderRow[] rows=OrderRow.Keys;
        static int Default(int i) => (int)rows[i].Key;
        // Saved settings keep these names.
        static string Saved(int i) => "Key."+rows[i].Action+(rows[i].Id==0?"":"."+rows[i].Id);

        readonly int[] bindings=new int[rows.Length];
        readonly string[] labels=new string[rows.Length],caps=new string[rows.Length];
        string layout,pan,previous;
        Keyboard device;
        internal string PanLabel { get { Refresh(); return pan; } }
        internal int Count => rows.Length;
        internal int GroupCount => OrderRow.Groups.Length;
        internal string GroupName(int group) => OrderRow.Groups[group];
        internal int Group(int i) => rows[i].Group;
        internal bool Optional(int i) => rows[i].Key==Key.None;
        internal string Name(int i) => rows[i].Name;
        internal static string Caption(Action action,int id=0,bool compact=false)
        {
            var row=OrderRow.Of(action,id);
            return compact ? row.Short??row.Name : row.Name;
        }
        internal static int Index(Action action,int id=0) => OrderRow.Of(action,id).Slot;
        internal string Label(int i) { Refresh(); return labels[i]; }
        internal string Hint(Action action,int id) =>
            OrderRow.HasKey(action,id,out var row) ? Label(row.Slot) : null;
        // What stands on the button: one key and nothing to hold with it.
        internal string Letter(Action action,int id) =>
            OrderRow.HasKey(action,id,out var row) && (bindings[row.Slot]&Shift)==0 && bindings[row.Slot]!=0 ? Label(row.Slot) : null;
        internal string Label(Action action,int id=0)
        {
            if (action!=Action.AirCycle || id!=-1) return Label(Index(action,id));
            Refresh();
            return previous;
        }
        internal bool Shifted(Action action,int id=0) => (bindings[Index(action,id)]&Shift)!=0;
        internal Key Physical(Action action,int id=0) => (Key)(bindings[Index(action,id)]&~Shift);
        internal bool Press(Keyboard k,Action action,int id=0) => Press(k,OrderRow.Of(action,id));
        internal bool Press(Keyboard k,OrderRow row)
        {
            if (k.altKey.isPressed) return false;
            if (row.Fixed!=Key.None && k[row.Fixed].wasPressedThisFrame) return true;
            int value=bindings[row.Slot];
            return value!=0 && ((value&Shift)!=0)==k.shiftKey.isPressed && k[(Key)(value&~Shift)].wasPressedThisFrame;
        }
        internal bool Held(Keyboard k,Action action) =>
            k!=null && k[Physical(action)].isPressed && Shifted(action)==k.shiftKey.isPressed && !k.altKey.isPressed;

        internal readonly Key[] Navigation={Key.UpArrow,Key.DownArrow,Key.LeftArrow,Key.RightArrow,
            Key.NumpadPlus,Key.NumpadMinus,Key.LeftShift,Key.RightShift,default,default,default,default,default,default,default,default};
        void NavigationKeys()
        {
            for (int i=0;i<8;i++) Navigation[8+i]=Physical(Action.PanUp+i);
        }

        internal BattleKeys(bool saved=true)
        {
            for (int i=0;i<rows.Length;i++)
                bindings[i]=saved?SavedOptions.Read(Saved(i),-1):Default(i);
            // A new command's default may already belong to a saved shortcut.
            for (int i=0;i<rows.Length;i++)
            {
                // Saved without a key, from when it needed none, counts as new.
                if (bindings[i]!=-1 && (bindings[i]!=0 || Optional(i))) continue;
                int value=Default(i);
                if (value!=0 && (Array.IndexOf(bindings,value)>=0 || Error(i,value,-1)!=null))
                    // A laptop may lack the keys beside the letters, so no order lands there by itself.
                    for (int key=(int)Key.Backquote;key<=(int)Key.F12;key++)
                        if ((key<(int)Key.PageDown || key>=(int)Key.F1) && Array.IndexOf(bindings,key)<0 &&
                            Error(i,key,-1)==null) { value=key; break; }
                bindings[i]=value;
            }
            for (int i=0;i<rows.Length;i++)
                if (Error(i,bindings[i],-1)!=null || bindings[i]!=0 && Array.IndexOf(bindings,bindings[i])!=i)
                {
                    UnityEngine.Debug.Assert(saved,"Invalid default key binding");
                    for (int j=0;j<rows.Length;j++) bindings[j]=Default(j);
                    break;
                }
            NavigationKeys();
        }

        // A player can open the menu before the first keyboard device arrives.
        static string PrintedCap(Keyboard keyboard,Key key)
        {
            if (key==Key.LeftCtrl) return "Ctrl";
            if (key is Key.Space or Key.Tab or >=Key.F1 and <=Key.F12) return key.ToString();
            // The layout may call the number pad's keys what it calls the row of digits.
            if (key is >=Key.Numpad0 and <=Key.Numpad9) return "Num "+(key-Key.Numpad0);
            var aside=key switch
            {
                Key.NumpadDivide=>"Num /", Key.NumpadMultiply=>"Num *", Key.NumpadPeriod=>"Num .", Key.NumpadEquals=>"Num =",
                Key.Insert=>"Ins", Key.End=>"End", Key.PageUp=>"PgUp", Key.PageDown=>"PgDn", _=>null
            };
            if (aside!=null) return aside;
            return Cap(keyboard?[key].displayName,key);
        }

        // The keyboard layout's own letter where the sheet can draw it, otherwise the US name of the same key.
        internal static string Cap(string printed,Key key)
        {
            if (!string.IsNullOrWhiteSpace(printed))
            {
                string cap=printed.Normalize().ToUpperInvariant();
                bool drawn=true;
                foreach (char c in cap) drawn&=c=='?' || FieldHud.Index(c)!=FieldHud.Index('?');
                if (drawn) return cap;
            }
            return key switch
            {
                Key.Backquote=>"`", Key.Quote=>"'", Key.Semicolon=>";", Key.Comma=>",", Key.Period=>".",
                Key.Slash=>"/", Key.Backslash=>@"\", Key.LeftBracket=>"[", Key.RightBracket=>"]",
                Key.Minus=>"-", Key.Equals=>"=", _=>key.ToString()
            };
        }

        void Refresh()
        {
            var keyboard=Keyboard.current;
            if (pan!=null && device==keyboard && layout==keyboard?.keyboardLayout) return;
            device=keyboard;
            layout=keyboard?.keyboardLayout;
            for (int i=0;i<bindings.Length;i++)
            {
                Key key=(Key)(bindings[i]&~Shift);
                if (key==Key.None) { caps[i]=labels[i]=null; continue; }
                string cap=PrintedCap(keyboard,key);
                caps[i]=cap;
                labels[i]=(bindings[i]&Shift)!=0?"Shift+"+cap:cap;
            }
            string CapOf(Action a) => caps[Index(a)];
            pan=string.Join(" ",CapOf(Action.PanUp),CapOf(Action.PanLeft),CapOf(Action.PanDown),CapOf(Action.PanRight));
            previous="Shift+"+CapOf(Action.All);
        }

        // Shift speeds the camera up and reverses the air-contact cycle.
        static bool Both(int i) => rows[i].Group==OrderRow.Camera || rows[i].Action==Action.All;
        internal string Error(int i,int value,int other)
        {
            if (value==0) return Optional(i) ? null : Name(i)+" needs a key. Assign a spare key first.";
            Key key=(Key)(value&~Shift);
            if (key==Key.LeftCtrl) return rows[i].Action==Action.CheckSight && value==(int)Key.LeftCtrl
                ? null : "Left Ctrl alone already shows the line of sight.";
            // The number pad's plus, minus and Enter are read already.
            if (key is not (>=Key.A and <=Key.Z or >=Key.Backquote and <=Key.Equals or Key.Space or Key.Tab
                or >=Key.F2 and <=Key.F12 or >=Key.Numpad0 and <=Key.Numpad9 or Key.NumpadDivide or Key.NumpadMultiply
                or Key.NumpadPeriod or Key.NumpadEquals or Key.Insert or Key.End or Key.PageUp or Key.PageDown) || key==Key.F8) return "The game needs that key itself. Try a letter or a function key.";
            if (rows[i].Action==Action.Guide && key==Key.Tab) return "Tab changes pages in the guide.";
            if (Both(i) && (value&Shift)!=0) return "This control needs a key without Shift.";
            int pair=Array.IndexOf(bindings,value^Shift);
            if (pair>=0 && pair!=i && pair!=other && (Both(i) || Both(pair)))
                return "Shift is already used by "+Name(pair)+". Choose another key.";
            return null;
        }

        internal bool Capture(Keyboard keyboard,int i,out int conflict,out string error)
        {
            conflict=-1;
            error=null;
            foreach (var control in keyboard.allKeys)
            {
                Key key=control.keyCode;
                if (!control.wasPressedThisFrame || key is Key.LeftShift or Key.RightShift) continue;
                if (key==Key.LeftCtrl)
                {
                    foreach (var held in keyboard.allKeys)
                        if (held.keyCode!=key && held.isPressed)
                        {
                            error="Press left Ctrl on its own.";
                            return true;
                        }
                }
                else if (keyboard.ctrlKey.isPressed || keyboard.altKey.isPressed || keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed)
                {
                    error="Use a single key or hold Shift with it.";
                    return true;
                }
                if (key is Key.Backspace or Key.Delete && Optional(i))
                {
                    bindings[i]=0;
                    Save(i);
                    return true;
                }
                int value=(int)key|(keyboard.shiftKey.isPressed?Shift:0);
                if (value==bindings[i]) return true;
                int taken=Array.IndexOf(bindings,value);
                error=Error(i,value,taken);
                if (error!=null) return true;
                if (taken>=0)
                {
                    error=Error(taken,bindings[i],i);
                    if (error==null) conflict=taken;
                }
                else
                {
                    bindings[i]=value;
                    Save(i);
                }
                return true;
            }
            return false;
        }

        internal void Swap(int i,int other)
        {
            (bindings[i],bindings[other])=(bindings[other],bindings[i]);
            Save(i,other);
        }

        internal void Defaults()
        {
            for (int i=0;i<rows.Length;i++) bindings[i]=Default(i);
            Save();
        }

        void Save(int changed=-1,int other=-1)
        {
            // Whoever keeps the usual key gets the new one when it changes.
            for (int i=0;i<rows.Length;i++)
                if (changed<0 || i==changed || i==other) SavedOptions.Write(Saved(i),bindings[i]==Default(i)?-1:bindings[i]);
            SavedOptions.Save();
            NavigationKeys();
            pan=null;
        }
    }
}
