from pathlib import Path
import numpy as np
import wave
rate=22050
n=rate*2
rng=np.random.default_rng(815)
t=np.arange(n)/rate
f=np.fft.rfftfreq(n,1/rate)
def noise(center,width):
    a=np.fft.irfft(np.fft.rfft(rng.normal(size=n))*np.exp(-.5*((f-center)/width)**2))
    return a/a.std()
# Five passes in two seconds. Use periodic modulation and circular noise filtering.
phase=np.pi*2.5*t+.12*np.sin(np.pi*t*3)
speed=np.abs(np.cos(phase))
cloth=noise(410,180)+.43*noise(1430,580)+.18*noise(3760,920)
sound=cloth*(.09+.91*speed**1.65)*(.9+.13*noise(17,10))
for i in range(90):
    at=rng.integers(n)
    length=rng.integers(320,900)
    p=np.arange(length)/rate
    q=np.arange(length)/length
    pitch=rng.uniform(480,2050)
    pop=np.sin(2*np.pi*p*pitch*(1+.36*q))*np.sin(q*np.pi)**.65*np.exp(-4*q)
    sound[(at+np.arange(length))%n]+=pop*rng.uniform(.5,4.8)*(.35+.65*speed[at])
sound-=sound.mean()
sound*=.88/np.max(np.abs(sound))
print('peak, rms, seam, rms delta',np.max(abs(sound)),sound.std(),abs(sound[0]-sound[-1]),np.diff(sound).std())
with wave.open(str(Path(__file__).with_name('Scrub.wav')),'wb') as w:
    w.setparams((1,2,rate,n,'NONE',''))
    w.writeframes((sound*32767).astype('<i2').tobytes())
