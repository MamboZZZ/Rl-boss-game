"""Build the 48 kHz mono combat takes from this project's credited recordings.
Requires Python 3 + numpy. Run with --recordings <Recorded> --out <new folder>.
"""
from pathlib import Path
from argparse import ArgumentParser
import wave
import numpy as np

cli=ArgumentParser()
cli.add_argument('--recordings',type=Path,required=True)
cli.add_argument('--out',type=Path,required=True)
opt=cli.parse_args()
opt.out.mkdir(exist_ok=False,parents=True)
RATE=48000
TAU=2*np.pi
rng=np.random.default_rng(8216)
# Layers added later draw from their own generator, so every older take stays bit for bit the same.
later=np.random.default_rng(417)


def time(seconds):
    return np.arange(round(seconds*RATE))/RATE


def take(key,k,t,rate=1,delay=0):
    with wave.open(str(opt.recordings/f'{key}_{k}.wav')) as f:
        assert f.getnchannels()==1 and f.getsampwidth()==2
        v=np.frombuffer(f.readframes(f.getnframes()),dtype='<i2')/32768
        return np.interp((t-delay)*f.getframerate()*rate,np.arange(v.size),v,left=0,right=0)


def band(v,lo,hi):
    # Zero phase for layered transients. Pad so a tail cannot wrap to the start.
    f=np.fft.rfftfreq(v.size*2,1/RATE)
    shape=1/(1+(f/hi)**6)
    if lo:shape*=1-1/(1+(f/lo)**4)
    return np.fft.irfft(np.fft.rfft(v,2*v.size)*shape)[:v.size]


def burst(t,low,high,attack,release,delay=0,source=None):
    n=band((source or rng).normal(size=len(t)),low,high)
    z=np.maximum(0,t-delay)
    return n/(np.std(n)+1e-9)*(1-np.exp(-z/attack))*np.exp(-z/release)


def body(t,start,end,drop,decay,delay=0):
    z=np.maximum(0,t-delay)
    phase=TAU*(end*z+(start-end)*drop*(1-np.exp(-z/drop)))
    return np.sin(phase)*np.exp(-z/decay)*(1-np.exp(-z/.0024))


def plates(t,pitch,decay,delay=0):
    # Inharmonic bronze modes. A second contact arrives after the shoulder settles.
    z=np.maximum(0,t-delay)
    s=np.zeros_like(z)
    for ratio,gain in ((1,.54),(1.52,.72),(2.26,.35),(3.84,.36),(5.47,.26),(7.21,.16)):
        s+=gain*np.sin(TAU*pitch*ratio*z)*np.exp(-z*(.89+.24*ratio)/decay)
    return s*(1-np.exp(-z/.0017))


def save(key,k,v,peak,room=.12,drive=1.21):
    direct=v.copy()
    for delay,gain in ((.031,.38),(.053,.5),(.083,-.255),(.113,.19),(.173,-.13),(.229,.09)):
        n=int((delay+rng.uniform(-.002,.002))*RATE)
        v[n:]+=room*gain*direct[:-n]
    v=band(v,36,15100)
    v[:42]*=np.linspace(0,1,42)
    v[-1800:]*=np.linspace(1,0,1800)
    v=np.tanh(v*drive/(np.max(abs(v))+1e-9))
    v*=10**(peak/20)/np.max(abs(v))
    with wave.open(str(opt.out/f'{key}_{k}.wav'),'wb') as w:
        w.setparams((1,2,RATE,len(v),'NONE','not compressed'))
        w.writeframes(np.rint(v*32767).astype('<i2').tobytes())
    print(f'{key}_{k}',round(len(v)/RATE,3),round(10*np.log10(np.mean(v*v)),1),'dB RMS')


for i in range(4):
    delta=rng.uniform(.96,1.055)
    # Closed contact, short edge and dry hide. Leave space after the first transient.
    t=time(.49)
    v=band(take('hit',i,t,1.04*delta),73,6600)*.79
    v+=.19*body(t,186,107, .016,.046,.004)
    v+=.076*plates(t,640*delta,.084,.009)
    v+=.155*burst(t,2100,8400,.0009,.019,.001)
    v+=.054*burst(t,260,1580,.008,.051,.063)
    save('cut',i,v,-3.9,.18)

    # Broad, slower thud and armour chatter for a clean overhead hit.
    t=time(.75)
    v=.65*band(take('heavy',i,t,.854*delta),62,4900)
    v+=.52*body(t,161,61*delta,.019,.095,.005)
    v+=.166*burst(t,780,8500,.001,.029,.002)
    v+=.089*plates(t,340*delta,.151,.022)
    v+=.105*burst(t,124,630,.009,.086,.04)
    v+=.12*take('step',i%3,t,.84,.104)
    # Four fifths of this take sat below 200 Hz, which small speakers do not play. The edge biting in, torn hide
    # and a short scrape of steel keep the heavy cut above the light one there too.
    v+=.235*burst(t,2100,9300,.0011,.031,.001,later)
    v+=.215*burst(t,430,2300,.0032,.064,.006,later)
    v+=.17*band(take('clash',(i+2)%6,t,1.13*delta,.005),1700,9000)*np.exp(-t*15)
    v+=.062*burst(t,900,5200,.021,.083,.052,later)
    save('cleave',i,v,-2.55,.26,2.35)

    # Impact on a blade, then an audible gap before a failing guard splinters.
    t=time(1.26)
    a=take('clash',i,t,.92*delta)
    v=band(a,310,12300)*np.exp(-t*2.36)
    v+=.14*body(t,380,155,.012,.039,.003)
    v+=.094*plates(t,808*delta,.189,.008)
    v+=.14*band(take('clash',5-i,t,1.12*delta,.044),800,10500)*np.exp(-t*8.1)
    save('parry',i,v,-3.55,.21)

    t=time(1.14)
    v=.81*band(take('clash',5-i,t,.74*delta),250,11500)*np.exp(-t*2.1)
    v+=.119*plates(t,510*delta,.23,.004)
    v+=.41*body(t,207,68*delta,.021,.093,.018)
    v+=.47*band(take('heavy',i,t,.92*delta,.034),90,5800)
    for k,d in enumerate((.045,.067,.105,.163,.244)):
        v+=.24*(.78**k)*band(take('clash',(i+k)%6,t,1.29-.11*k,d),820,10000)*np.exp(-np.maximum(t-d,0)*11)
        v+=.13*(.7**k)*burst(t,670,8100,.001,.025,d)
    save('rupture',i,v,-2.15,.27)

for i in range(3):
    delta=rng.uniform(.939,1.059)
    # A rush of air followed by a thin high edge. Brightest just before contact.
    t=time(.45)
    air=burst(t,285,2330,.026,.118)
    narrow=burst(t,1800,6100,.019,.058,.023)
    v=.78*band(take('swing',i,t,1.06*delta),74,3800)*np.exp(-t*3.74)
    v+=.77*air*np.exp(-((t-.064)/.071)**2)+.28*narrow
    v+=.11*np.sin(TAU*(990*t-1220*t*t))*np.exp(-((t-.065)/.042)**2)
    save('draw',i,v,-6.5,.11)

    # Plate movement at the end of an evasive step and a separate soil scuff.
    t=time(.43)
    v=.19*burst(t,680,4600,.008,.068)
    for j,d in enumerate((.006,.039,.086,.148)):
        v+=.084*plates(t,delta*(770-62*j),.042,d)
        v+=.109*burst(t,1560,6300,.0007,.019,d)
    v+=.17*band(take('step',i,t,1.4),240,4200)
    save('tackle',i,v,-9.5,.07)

    t=time(.54)
    v=.58*take('step',i,t,.91*delta)
    v+=.19*burst(t,94,2300,.005,.115)
    v+=.1*burst(t,1450,6300,.017,.097,.026)
    for _ in range(18):
        v+=rng.uniform(.033,.174)*burst(t,850,6100,.0003,.0048,rng.uniform(.014,.211))
    save('gravel',i,v,-8.25,.08)

    # Low body contact reaches the floor before the loose buckles settle.
    t=time(1.24)
    v=.67*band(take('ko',i,t,.76*delta),53,1650)
    v+=.56*body(t,115,47,.022,.14,.007)
    v+=.33*burst(t,72,1080,.01,.082,.011)
    v+=.179*take('step',i,t,.83,.063)
    v+=.116*burst(t,650,3800,.026,.131,.034)
    for j,d in enumerate((.052,.113,.194,.307,.437)):
        v+=.084*(.71**j)*plates(t,(620-j*37)*delta,.08,d)
        v+=.117*(.73**j)*burst(t,1100,4900,.001,.037,d)
    save('fall',i,v,-3.35,.23)

