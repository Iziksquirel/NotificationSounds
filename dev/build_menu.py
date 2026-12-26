# Usage: python3 -I build_menu.py <Epitaph.exe>. Assembles social_menu.asm and writes ../NotificationSounds/SocialMenuCode.cs.
import struct,subprocess,sys,os
from os.path import dirname,abspath,join
here=dirname(abspath(__file__)); out='/tmp/social_menu.bin'
subprocess.check_call(['nasm','-f','bin',join(here,'social_menu.asm'),'-o',out])
b=open(out,'rb').read(); d=open(sys.argv[1],'rb').read()
rd=lambda a,n:d[a-0x140001000+0x400:][:n]                     # all addresses are in the code section, client 0.1.825a
LIST=0x1406AF8F0
sites=[('list',0x1406AFC9E,40),('grow',0x1406AFC34,8),('select',0x1406AFEDA,48),('opened',0x1406B054C,21),('end',0x1406B05CD,14),
       ('sound',0x1406A4450,77),('help',0x1406D2768,55),('mine',0x1406D2786,11),('label',0x1406A4690,48),('titlecode',0x1406D8813,13),
       ('title',0x1406D9210,20),('cancel',0x1406A7C50,57),('after',0x1406A78B4,8)]
hx=lambda x:', '.join(f'0x{c:02X}' for c in x)
rows=lambda x,n=24:',\n        '.join(hx(x[i:i+n]) for i in range(0,len(x),n))
s='''namespace NotificationSounds;

// Written by dev/build_menu.py from dev/social_menu.asm. Do not edit.
internal static class SocialMenuCode
{
    /// <summary>The blocks. Starts with the offsets of list, select, help, label, title, cancel and the table.</summary>
    public static readonly byte[] Code =
    [
        %s
    ];

    /// <summary>What the game's code must look like, by distance from the start of its list function.</summary>
    public static readonly (int At, byte[] Code)[] Expected =
    [
%s
    ];
}
'''%(rows(b),'\n'.join(f'        (0x{a-LIST&0xffffffff:X}, [{hx(rd(a,n))}]),   // {k}' if a>=LIST else f'        (-0x{LIST-a:X}, [{hx(rd(a,n))}]),   // {k}' for k,a,n in sites))
open(join(here,'../NotificationSounds/SocialMenuCode.cs'),'w').write(s); print(len(b),struct.unpack('<7I',b[:28]))
