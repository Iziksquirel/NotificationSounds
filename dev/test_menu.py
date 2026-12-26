# Runs the game's own menu functions with the Social menu blocks put in (Unicorn). Usage: python3 test_menu.py <Epitaph.exe>
import sys,struct,re
from os.path import dirname,abspath,join
from unicorn import *; from unicorn.x86_const import *
h=dirname(abspath(__file__)); d=open(sys.argv[1],'rb').read()
src=open(join(h,'../NotificationSounds/SocialMenu.cs')).read(); gen=open(join(h,'../NotificationSounds/SocialMenuCode.cs')).read()
blob=bytearray(int(x,16) for x in re.findall(r'0x([0-9A-F]{2})\b',gen[:gen.index('What the game')]))
nums=lambda t:[int(x,16) if x!='0' else 0 for x in re.findall(r'\b(?:0x)?([0-9A-F]+)\b(?=[,)\s])',t)]
T=[int(x,0) for x in re.findall(r'0x[0-9A-F]+|\b0\b',src[src.index('long[] Table'):].split('];')[0])]
P=[(int(a),int(b,16)) for a,b in re.findall(r'\((\d), 0x([0-9A-F]+)\)',src)]
assert len(T)==15 and len(P)==6
NOTES,CAVE,HEAP,MENU,STK,OUT=0x20000000,0x13F000000,0x30000000,0x40000000,0x50000000,0x60000000
off=struct.unpack('<7I',blob[:28])
for i,a in enumerate(T): struct.pack_into('<Q',blob,off[6]+8*i,a or NOTES)
class G:
    def __init__(s,patched=True):
        u=s.u=Uc(UC_ARCH_X86,UC_MODE_64); s.heap=HEAP; s.live={}; s.sounds=[]; s.stop=set()
        u.mem_map(0x140000000,0x4000000)
        for v,r,n in ((0x1000,0x400,0x1520a00),(0x1522000,0x1520e00,0x2778800),(0x3c9b000,0x3c99600,0x53400)): u.mem_write(0x140000000+v,d[r:r+n])
        for a in (NOTES,CAVE,HEAP,MENU,STK,OUT): u.mem_map(a,0x100000)
        if patched:
            u.mem_write(CAVE,bytes(blob))
            for b,a in P:
                op=0xE8 if u.mem_read(a,1)[0]==0xE8 else 0xE9
                u.mem_write(a,bytes([op])+struct.pack('<i',CAVE+off[b]-(a+5)))
        u.mem_write(0x141522958,struct.pack('<QQ',0x140000100,0x140000200))      # GetProcessHeap, HeapFree
        s.q(MENU+0x3408,-1); u.mem_write(MENU+0x5384,b'\xff'); s.q(MENU+0x2770,-1); s.q(MENU+0x15f0,64); s.q(MENU+0x15f8,OUT+0x8000)
        u.hook_add(UC_HOOK_CODE,s.hook)
    def q(s,a,v=None):
        if v is None: return struct.unpack('<q',s.u.mem_read(a,8))[0]
        s.u.mem_write(a,struct.pack('<q',v))
    def w(s,a,v): s.u.mem_write(a,struct.pack('<H',v))
    def reg(s,r,v=None):
        r=globals()['UC_X86_REG_'+r]
        if v is None: return s.u.reg_read(r)
        s.u.reg_write(r,v)
    def ret(s,rax=None):
        assert s.reg('RSP')%16==8,'stack not aligned'
        sp=s.reg('RSP'); s.reg('RIP',s.q(sp)&(1<<64)-1); s.reg('RSP',sp+8)
        for r in ('RCX','RDX','R8','R9','R10','R11'): s.reg(r,0xDEAD0000DEAD)       # what a real call may leave behind
        s.reg('RAX',0xDEAD if rax is None else rax)
    def alloc(s,n): a=s.heap; s.heap+=(n+31)&~15; s.live[a]=n; s.u.mem_write(a,b'\xcc'*n); return a
    def hook(s,u,a,n,_):
        if a in s.stop: s.at=a; u.emu_stop()
        elif a==0x140C0EBC0: assert s.reg('RDX')==0; s.ret(s.alloc(s.reg('R8')))
        elif a==0x1414B4F50:
            v=s.reg('RCX'); c,p=s.q(v),s.q(v+8); m=s.alloc(max(8,2*c))
            if c: u.mem_write(m,bytes(u.mem_read(p,c))); del s.live[p]
            s.q(v,max(8,2*c)); s.q(v+8,m); s.ret()
        elif a==0x140000100: s.ret(1)
        elif a==0x140000200: del s.live[s.reg('R8')]; s.ret(1)
        elif a==0x1406A4450: s.sounds.append(s.reg('RDX')); s.ret()
    def call(s,f,rcx=MENU,rdx=0,r8=0,stop=()):
        keep={r:0x1111111100+i for i,r in enumerate(('RBX','RSI','RDI','R12','R13','R14','R15','RBP'))}
        for r,v in keep.items(): s.reg(r,v)
        s.reg('RCX',rcx); s.reg('RDX',rdx); s.reg('R8',r8); s.reg('RSP',STK+0x80000-8); s.q(STK+0x80000-8,0x140000300)
        s.stop={0x140000300,*stop}; s.at=None; s.u.emu_start(f,0,count=200000)
        assert s.at in s.stop,hex(s.reg('RIP'))
        if s.at==0x140000300:
            for r,v in keep.items(): assert s.reg(r)==v,r
            assert s.reg('RSP')==STK+0x80000
    def list(s,state=None):
        st=struct.unpack('<H',s.u.mem_read(MENU+0x51d6,2))[0] if state is None else state
        s.call(0x1406AF8F0,OUT,MENU,st); c,p,n=(s.q(OUT+8*i) for i in range(3)); assert n<=c
        r=bytes(s.u.mem_read(p,n)) if n else b''
        if c: del s.live[p]
        assert not s.live,'memory left over'
        return r
    def text(s,f,*a):
        s.call(f,OUT,*a); c,p,n=(s.q(OUT+8*i) for i in range(3)); r=bytes(s.u.mem_read(p,n)).decode(); assert c==n
        del s.live[p]; return r
    def cursor(s,v=None): return s.q(MENU+0x48e0,v)
cases=0
def eq(a,b):
    global cases
    cases+=1; assert a==b,(a,b)
import itertools
LABEL,CONFIRM=0x1406A4690,0x1406AFE80
# every other menu is the same with and without the blocks
for st,party,req,busy,town in itertools.product((0,9,10,12,0x62),(0,1,2),(0,1),(0,1),(0,1)):
    r=[]
    for p in (0,1):
        g=G(p); g.u.mem_write(MENU+0x5380,bytes([party])); g.q(MENU+0xce8,req); g.u.mem_write(MENU+0x51a4,bytes([busy])); g.u.mem_write(MENU+0x5207,bytes([town]))
        g.q(MENU+0x8f8,OUT+0x100); g.w(MENU+0x51d6,st)
        if st==0: g.stop=set()
        r.append(g.list() if st else g.list())
    eq(r[1],r[0]+(b'\x40' if st==0x62 else b''))
    for c in r[0]: eq(G(1).text(LABEL,MENU,c),G(0).text(LABEL,MENU,c))
# through the whole thing
for party,req in itertools.product((0,1),(0,1)):
    g=G(); g.u.mem_write(MENU+0x5380,bytes([party])); g.q(MENU+0xce8,req); g.w(MENU+0x51d6,0x62); g.u.mem_write(NOTES,bytes([0,1,0,1]))
    l=g.list(); n=len(l)-1; eq(l[n],0x40); eq(g.text(LABEL,MENU,0x40),'Notifications'); g.cursor(n)
    g.call(CONFIRM); eq(g.sounds,[0x12]); eq(g.cursor(),0); eq(g.list(),b'\x41\x42\x43'); eq(g.q(MENU+0x49e0)&0xffffffff,0xfffffffe)
    names=lambda:[g.text(LABEL,MENU,c) for c in g.list()]
    eq(names(),['Party Invites: On','Tells: Off','Card Requests: On'])
    eq(g.list(9)[2:],b'\x17'); eq(g.list(),b'\x41\x42\x43')                       # asking for another state changes nothing
    for row in range(3):
        g.cursor(row); g.call(CONFIRM); eq(g.cursor(),row)
    eq(names(),['Party Invites: Off','Tells: On','Card Requests: Off']); eq(bytes(g.u.mem_read(NOTES,4)),b'\1\0\1\0')
    # the title call, the help line and cancel, from the middle of their functions
    for s,want in ((1,'Notifications'),(0,G(0).text(0x14014AD20,1))):
        k=G(); k.u.mem_write(NOTES,bytes([s])); k.reg('RBP',STK+0x40000); k.reg('RDX',1); k.reg('RSP',STK+0x30000); k.stop={0x1406D921C}; k.u.emu_start(0x1406D9210,0,count=9999)
        v=STK+0x40000+0x380; eq(k.reg('RIP'),0x1406D921C); eq(bytes(k.u.mem_read(k.q(v+8),k.q(v+16))).decode(),want)
    g.reg('RDI',MENU); g.reg('R12',0x40); g.reg('RBX',MENU+0x3408); g.reg('RSP',STK+0x30000); g.stop={0x1406A78B4,0x1406A7C67}
    g.u.emu_start(0x1406A7C50,0,count=9999); eq(g.at,0x1406A78B4); eq(g.sounds[-1],0x13); eq(g.cursor(),n); eq(g.list(),l)
    g.reg('RDI',MENU); g.reg('R12',0x40); g.reg('RSP',STK+0x30000); g.stop={0x1406A78B4,0x1406A7C67}; g.u.emu_start(0x1406A7C50,0,count=9999); eq(g.at,0x1406A7C67)
    g.cursor(n); g.call(CONFIRM); g.w(MENU+0x51d6,0); g.q(MENU+0x8f8,OUT+0x100); g.list(); g.w(MENU+0x51d6,0x62); eq(g.list(),l)   # closed from outside
for code in range(1,0x44):
    if 0x1a<code<0x40: continue
    r=[]
    for p in (0,1):
        k=G(p); k.reg('RBP',STK+0x40000); k.reg('RSP',STK+0x3FF80); k.reg('RDI',MENU); k.reg('RCX',OUT); k.reg('RAX',0); k.u.mem_write(OUT,bytes([code])); k.q(STK+0x40000-0x28,1)
        if code>=0x40 and not p: r.append((None,)); continue
        k.stop={0x1406D2806,0x1406D2830}; k.u.emu_start(0x1406D2768,0,count=9999); x=k.reg('RDX')
        r.append((k.at,x and bytes(k.u.mem_read(x,k.q(STK+0x40000+8)))) if x else (k.at,))
    if code<0x40: eq(r[0],r[1])
    else: eq(r[1],(0x1406D2806,b'Choose what plays a sound.' if code==0x40 else b'Turn this sound on or off.'))
# confirm on the game's own entries does the same as before
for code_row,busy in itertools.product(range(3),(0,1)):
    r=[]
    for p in (0,1):
        g=G(p); g.w(MENU+0x51d6,0x62); g.u.mem_write(MENU+0x5380,b'\1'); g.u.mem_write(MENU+0x51a4,bytes([busy])); g.cursor(code_row)
        g.call(CONFIRM,stop=(0x1406B1CF0,)); r.append((g.at,g.sounds,bytes(g.u.mem_read(MENU,0x6000)),g.reg('RCX') if g.at!=0x140000300 else 0))
    eq(r[0],r[1])
print('checks passed:',cases)
