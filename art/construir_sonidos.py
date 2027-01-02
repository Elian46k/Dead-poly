# Sintetiza todos los sonidos del juego (no usa grabaciones ni muestras de terceros).
#   blender -b --disable-autoexec --python art/construir_sonidos.py
# Se usa Blender solo porque su Python trae numpy. Resultado: assets/sonidos/*.wav
import os, wave
import numpy as np

SR = 44100
DESTINO = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'assets', 'sonidos')
azar = np.random.default_rng(7)

def tiempo(dur): return np.arange(int(SR * dur)) / SR

def paso_bajo(x, fc):
    k = 1 - np.exp(-2 * np.pi * np.broadcast_to(fc, x.shape) / SR)
    y = np.empty_like(x); a = 0.0
    for i in range(len(x)):
        a += k[i] * (x[i] - a); y[i] = a
    return y

def ruido(n): return azar.uniform(-1, 1, n)

def tono(t, f0, f1, caida):
    """Seno que baja de f0 a f1."""
    return np.sin(2 * np.pi * np.cumsum(f1 + (f0 - f1) * np.exp(-t * caida)) / SR)

def guardar(nombre, x, pico):
    t = np.arange(len(x)) / SR
    x = x * np.minimum(t / 0.001, 1) * np.minimum((t[-1] - t) / 0.02, 1)
    x = x * pico / np.abs(x).max()
    with wave.open(os.path.join(DESTINO, nombre + '.wav'), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype('<i2').tobytes())
    print("WAV", nombre, round(len(x) / SR, 2), "s")

# ---------------------------------------------------------------- disparos
def disparo(dur, brillo, caida, grave, caida_grave, peso, chasquido, cola=0.0):
    t = tiempo(dur)
    cuerpo = paso_bajo(ruido(len(t)), 300 + brillo * np.exp(-t * 25)) * np.exp(-t * caida) * 2.5
    golpe = tono(t, grave * 3, grave, 35) * np.exp(-t * caida_grave) * peso
    seco = ruido(len(t)) * np.exp(-t * 400) * chasquido
    eco = paso_bajo(ruido(len(t)), 900) * np.exp(-t * 7) * cola
    return np.tanh((cuerpo + golpe + seco + eco) * 1.6)

guardar('disparo_escopeta', disparo(0.55, 4500, 13, 60, 12, 1.0, 0.7, 0.5), 0.85)
guardar('disparo_desert_eagle', disparo(0.45, 7000, 18, 80, 16, 0.9, 1.2, 0.3), 0.8)
doble = disparo(0.65, 3500, 10, 45, 9, 1.3, 0.8, 0.7)
doble[int(0.018 * SR):] += 0.8 * disparo(0.65, 5000, 14, 55, 12, 0.8, 0.6)[:-int(0.018 * SR)]  # dos cañones
guardar('disparo_recortada', doble, 0.9)
t = tiempo(0.12)
guardar('disparo_gatling', disparo(0.12, 5000, 45, 110, 40, 0.6, 0.8) + 0.25 * np.sin(2 * np.pi * 1900 * t) * np.exp(-t * 60), 0.5)
guardar('disparo_aa12', disparo(0.3, 2800, 20, 55, 18, 1.4, 0.5, 0.25), 0.75)
guardar('disparo_mp5', disparo(0.16, 8500, 38, 130, 35, 0.5, 1.0), 0.55)

# ---------------------------------------------------------------- recargas
def golpe_metal(frecuencias, caida, dur=0.09, aire=0.8):
    t = tiempo(dur)
    x = sum(np.sin(2 * np.pi * f * t + azar.uniform(0, 6)) for f in frecuencias) / len(frecuencias)
    return (x + ruido(len(t)) * np.exp(-t * 300) * aire) * np.exp(-t * caida)

def roce(dur, fc):
    t = tiempo(dur)
    return paso_bajo(ruido(len(t)), fc) * np.sin(np.pi * t / dur) ** 2

def mezcla(dur, piezas):
    """Cada pieza: (momento de 0 a 1, sonido, volumen)."""
    x = np.zeros(int(SR * dur))
    for momento, s, v in piezas:
        i = int(momento * dur * SR); n = min(len(s), len(x) - i)
        x[i:i + n] += s[:n] * v
    return x

clic = lambda: golpe_metal((2100, 3400, 5200), 70)
clac = lambda: golpe_metal((650, 1250, 2700), 45, 0.12)
tope = lambda: golpe_metal((180, 420, 900), 35, 0.15, 0.5)

# La duración coincide con "TiempoRecarga" de cada arma (assets/armas).
guardar('recarga_desert_eagle', mezcla(0.98, [(0.05, clic(), 0.7), (0.10, roce(0.14, 2500), 0.8),
    (0.48, clac(), 0.9), (0.76, golpe_metal((1500, 2300, 4100), 55), 0.8), (0.86, clac(), 1.0)]), 0.6)
guardar('recarga_recortada', mezcla(0.91, [(0.04, clac(), 1.0), (0.12, roce(0.1, 1500), 0.6),
    (0.36, golpe_metal((900, 1800), 60), 0.7), (0.52, golpe_metal((1000, 1900), 60), 0.7),
    (0.80, tope(), 1.0), (0.81, clac(), 1.0)]), 0.65)
guardar('recarga_aa12', mezcla(1.54, [(0.05, clic(), 0.8), (0.09, roce(0.25, 1800), 0.8), (0.46, tope(), 1.0),
    (0.53, clic(), 0.8), (0.74, roce(0.14, 3000), 0.7), (0.87, clac(), 1.0), (0.89, tope(), 0.7)]), 0.65)
guardar('recarga_mp5', mezcla(1.12, [(0.06, clic(), 0.8), (0.11, roce(0.15, 3000), 0.6),
    (0.50, clac(), 0.8), (0.74, roce(0.08, 4000), 0.7), (0.86, golpe_metal((1200, 3100, 4700), 50), 1.0)]), 0.55)
t = tiempo(2.45)
frec = np.interp(t, [0, 0.5, 1.7, 2.45], [320, 60, 60, 340])
fuerza = np.interp(t, [0, 0.5, 0.7, 1.7, 2.45], [0.5, 0.1, 0.0, 0.0, 0.6])
motor = np.sign(np.sin(2 * np.pi * np.cumsum(frec) / SR)) * fuerza
cadena = [(m, golpe_metal((1400, 2600), 90, 0.05), 0.5) for m in np.linspace(0.30, 0.62, 9)]
guardar('recarga_gatling', paso_bajo(motor, 1500) + mezcla(2.45, cadena + [(0.22, tope(), 1.0), (0.68, tope(), 1.0), (0.72, clac(), 0.9)]), 0.6)

# ---------------------------------------------------------------- explosiones
# Barril: trueno grave con madera que cae.
t = tiempo(1.1)
fc = 250 + 3500 * np.exp(-t * 14)
trueno = paso_bajo(paso_bajo(ruido(len(t)), fc), fc) * np.exp(-t * 4.5) * 3.2
golpe = tono(t, 145, 35, 9) * np.exp(-t * 5.5)
astillas = np.zeros_like(t)
for ini in azar.uniform(0.05, 0.6, 28):
    i = int(ini * SR); n = int(0.012 * SR)
    astillas[i:i + n] += ruido(n) * np.exp(-np.arange(n) / (0.002 * SR)) * (0.7 - ini)
guardar('explosion', np.tanh((trueno + golpe + 0.45 * astillas) * 1.4), 0.9)
# Granada: más seca y aguda, con metralla que silba.
t = tiempo(0.8)
seco = paso_bajo(ruido(len(t)), 600 + 7000 * np.exp(-t * 20)) * np.exp(-t * 9) * 2.8
golpe = tono(t, 220, 55, 20) * np.exp(-t * 10)
metralla = np.zeros_like(t)
for ini, f in zip(azar.uniform(0.02, 0.3, 10), azar.uniform(2500, 6000, 10)):
    i = int(ini * SR); s = tiempo(0.14)
    metralla[i:i + len(s)] += tono(s, f, f * 0.6, 12) * np.exp(-s * 30)
guardar('granada', np.tanh((seco + golpe + 0.2 * metralla) * 1.5), 0.85)
