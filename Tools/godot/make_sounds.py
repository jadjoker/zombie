"""
Placeholder sound effects for the Godot port, made from code (no downloads, nothing to license).
Writes 16-bit mono .wav files into godot/assets/sounds, one per Sfx name. Rerun after tweaking:

    python Tools/godot/make_sounds.py            (all)
    python Tools/godot/make_sounds.py rifle_shoot  (just that one)

Every sound is built from a few pieces: noise and tones shaped by envelopes and filters, plus a little room
reverb. Swap any file for a real recording later; keep the name and the game picks it up.
"""
import os
import wave
import zlib
import numpy as np

SR = 44100
OUT = os.path.join(os.path.dirname(__file__), "..", "..", "godot", "assets", "sounds")
rng = np.random.default_rng(7)
# Real recordings live under these names (Tools/godot/import_sounds.py); their recipes are kept as a fallback.
RECORDED = {"rifle_shoot", "shotgun_shoot"}
# The Gore Vac's `gorevac_*` sounds are the old files kept as they were (user's ask); no recipe writes them.


# ---- building blocks -------------------------------------------------------------------------------------

def t(seconds):
    return np.arange(int(SR * seconds)) / SR


def noise(seconds):
    return rng.uniform(-1, 1, int(SR * seconds))


def env(n, attack=0.002, decay=0.2, hold=0.0):
    """Fast attack, optional hold, exponential decay (decay = time to fall to ~5%)."""
    x = np.arange(n) / SR
    a = np.clip(x / max(attack, 1e-5), 0, 1)
    d = np.where(x < attack + hold, 1.0, np.exp(-3.0 * (x - attack - hold) / max(decay, 1e-5)))
    return a * d


def bell(n, peak=0.5):
    """Smooth rise and fall, peaking at `peak` (0-1) of the length."""
    x = np.linspace(0, 1, n)
    up = np.clip(x / peak, 0, 1)
    down = np.clip((1 - x) / (1 - peak), 0, 1)
    return np.sin(np.minimum(up, down) * np.pi / 2) ** 2


def spectral(x, lo=None, hi=None, slope=1.0):
    """Static band filter in the frequency domain (soft edges)."""
    f = np.fft.rfftfreq(len(x), 1 / SR)
    g = np.ones_like(f)
    if lo:
        g *= 1 / (1 + (lo / np.maximum(f, 1)) ** (2 * slope))
    if hi:
        g *= 1 / (1 + (f / hi) ** (2 * slope))
    return np.fft.irfft(np.fft.rfft(x) * g, len(x))


def sweep_lp(x, f_start, f_end, poles=3):
    """Lowpass (a few one-pole stages, so it is dark enough) whose cutoff glides from f_start to f_end (Hz)."""
    fc = np.geomspace(max(f_start, 1), max(f_end, 1), len(x))
    a = 1 - np.exp(-2 * np.pi * fc / SR)
    y = np.asarray(x, dtype=float)
    for _ in range(poles):
        out = np.empty_like(y)
        s = 0.0
        for i in range(len(y)):
            s += a[i] * (y[i] - s)
            out[i] = s
        y = out
    return y


def bandsweep(x, f_start, f_end, width=0.6):
    """A moving band: lowpass at f*(1+width) minus lowpass at f*(1-width)."""
    return sweep_lp(x, f_start * (1 + width), f_end * (1 + width)) - sweep_lp(x, f_start * (1 - width), f_end * (1 - width))


def tone(seconds, f0, f1=None, shape="sine"):
    """A tone gliding (exponentially) from f0 to f1."""
    n = int(SR * seconds)
    f = np.geomspace(f0, f1 or f0, n)
    ph = 2 * np.pi * np.cumsum(f) / SR
    if shape == "sine":
        return np.sin(ph)
    if shape == "saw":
        return 2 * ((ph / (2 * np.pi)) % 1) - 1
    if shape == "square":
        return np.sign(np.sin(ph))
    if shape == "tri":
        return 2 * np.abs(2 * ((ph / (2 * np.pi)) % 1) - 1) - 1
    raise ValueError(shape)


def pad(x, seconds):
    n = int(SR * seconds)
    return np.pad(x, (0, max(0, n - len(x))))[:max(n, len(x))]


def mix(*parts, length=None):
    """Adds (signal, start_seconds, gain) parts together."""
    end = max(int(start * SR) + len(sig) for sig, start, _ in parts)
    if length:
        end = max(end, int(length * SR))
    out = np.zeros(end)
    for sig, start, gain in parts:
        i = int(start * SR)
        out[i:i + len(sig)] += sig * gain
    return out


def reverb(x, room=0.25, wet=0.25, bright=4000):
    """Short room tail: convolve with decaying filtered noise (FFT)."""
    ir = spectral(noise(room), hi=bright) * env(int(SR * room), 0.001, room * 0.7)
    ir[0] = 0
    n = len(x) + len(ir)
    wetsig = np.fft.irfft(np.fft.rfft(x, n) * np.fft.rfft(ir, n), n)
    wetsig /= max(np.max(np.abs(wetsig)), 1e-9)
    dry = np.pad(x, (0, len(ir)))
    return dry + wetsig * wet * np.max(np.abs(x))


def drive(x, amount=2.0):
    """Soft saturation for punch."""
    return np.tanh(x * amount) / np.tanh(amount)


def finish(x, peak=0.9, fade=0.01):
    """Removes DC, eases the first 1.5 ms in and the end out (a tenth of the sound, 10 to 60 ms, on a cosine: a
    straight 10 ms cut left a click on sounds still ringing at their end), then sets the peak."""
    x = x - np.mean(x)
    k = int(SR * 0.0015)
    if len(x) > 4 * k:
        x[:k] *= np.linspace(0, 1, k)
    n = int(SR * min(0.06, max(fade, len(x) / SR * 0.1)))
    if len(x) > 2 * n:
        x[-n:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, n))
    m = np.max(np.abs(x))
    return x / m * peak if m > 0 else x


LOOPS = set()   # sounds looped in game (loop_mode in their .import): crossfaded end into start, no fades


def seamless(x, overlap=0.2):
    """Folds the last `overlap` seconds over the start so the loop point is smooth."""
    k = int(SR * overlap)
    x = np.asarray(x, dtype=float)
    head, body, tail = x[:k], x[k:-k], x[-k:]
    w = np.linspace(0, 1, k)
    return np.concatenate([head * w + tail * (1 - w), body])


def save(name, x, peak=0.9):
    if name in LOOPS:
        x = seamless(x)
        x = (x - np.mean(x)) / np.max(np.abs(x - np.mean(x))) * peak
    else:
        x = finish(np.asarray(x, dtype=float), peak)
    os.makedirs(OUT, exist_ok=True)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())


# ---- reusable sound shapes ---------------------------------------------------------------------------------

def click(freq=3500, seconds=0.03, ring=0.012):
    n = int(SR * seconds)
    body = spectral(noise(seconds), lo=freq * 0.5, hi=freq * 1.8) * env(n, 0.0005, ring)
    ping = tone(seconds, freq * 1.1) * env(n, 0.0005, ring * 0.7) * 0.4
    return body + ping


def thump(seconds=0.25, f0=120, f1=45, decay=0.18):
    n = int(SR * seconds)
    return tone(seconds, f0, f1) * env(n, 0.001, decay)


def whoosh(seconds, f0, f1, peak=0.5, width=0.5):
    n = int(SR * seconds)
    return bandsweep(noise(seconds), f0, f1, width) * bell(n, peak)


def squelch(seconds=0.35, low=250, high=1400, wet=1.0):
    """Wet organic burst: noise through a wobbling lowpass, a few sub-bursts."""
    n = int(SR * seconds)
    x = np.zeros(n)
    for _ in range(rng.integers(3, 6)):
        start = rng.uniform(0, seconds * 0.35)
        dur = rng.uniform(0.05, seconds * 0.6)
        f_a, f_b = rng.uniform(low, high), rng.uniform(low * 0.5, high * 0.6)
        burst = sweep_lp(noise(dur), f_a, f_b) * env(int(SR * dur), 0.002, dur * 0.5)
        i = int(start * SR)
        x[i:i + len(burst)] += burst[:n - i] * rng.uniform(0.5, 1.0)
    x = spectral(x, hi=high * 1.5)
    # bubbly wet pops
    for _ in range(int(4 * wet)):
        dur = rng.uniform(0.02, 0.05)
        pop = tone(dur, rng.uniform(250, 500), rng.uniform(600, 1200)) * env(int(SR * dur), 0.001, dur * 0.6)
        i = int(rng.uniform(0, seconds * 0.6) * SR)
        x[i:i + len(pop)] += pop[:n - i] * 0.25
    return x


def blub(f0=280, f1=900, seconds=0.07):
    return tone(seconds, f0, f1) * env(int(SR * seconds), 0.002, seconds * 0.6)


def chime(freqs, step=0.08, ring=0.5, shape="sine"):
    parts = []
    for i, f in enumerate(freqs):
        s = ring + 0.05
        n = int(SR * s)
        partial = tone(s, f, shape=shape) + 0.3 * tone(s, f * 2.01) + 0.12 * tone(s, f * 3.02)
        parts.append((partial * env(n, 0.003, ring), i * step, 1.0))
    return mix(*parts)


def gunshot(boom_hz=80, body_hi=3200, tail=0.45, crack=1.0, scale=1.0):
    crack_s = spectral(noise(0.02), lo=2500) * env(int(SR * 0.02), 0.0003, 0.006)
    body = spectral(noise(0.25), lo=300, hi=body_hi) * env(int(SR * 0.25), 0.0008, 0.08 * scale)
    boom = tone(0.35 * scale, boom_hz * 1.8, boom_hz * 0.7) * env(int(SR * 0.35 * scale), 0.001, 0.14 * scale)
    tail_s = spectral(noise(tail), hi=1400) * env(int(SR * tail), 0.01, tail * 0.6)
    shot = mix((crack_s, 0, 1.2 * crack), (body, 0, 1.0), (boom, 0, 1.3), (tail_s, 0.01, 0.35))
    return reverb(drive(shot, 2.5), room=0.6 * scale, wet=0.35)


def zap(seconds, f0, f1, buzz=0.4):
    n = int(SR * seconds)
    base = tone(seconds, f0, f1, "saw")
    fm = tone(seconds, f0 * 0.5, f1 * 0.5) * buzz
    return spectral(base * (1 + fm), hi=6000) * bell(n, 0.15)


def pluck(freq, seconds=0.6, damp=0.996):
    """Karplus-Strong string: a twang (harpoon strands)."""
    n = int(SR * seconds)
    p = max(2, int(SR / freq))
    buf = rng.uniform(-1, 1, p)
    out = np.empty(n)
    for i in range(n):
        out[i] = buf[i % p]
        buf[i % p] = damp * 0.5 * (buf[i % p] + buf[(i + 1) % p])
    return out


def steel(f, ring=0.15):
    """A struck piece of steel: a few inharmonic partials."""
    s_ = ring + 0.05
    x = tone(s_, f) + 0.6 * tone(s_, f * 2.32) + 0.35 * tone(s_, f * 4.25) + 0.2 * tone(s_, f * 6.8)
    return x * env(int(SR * s_), 0.0005, ring)


def presence(x, amount=0.5, cut=180, top=2200):
    """Small speakers (laptops, phones, a Steam Deck) hardly play under ~150 Hz, so a boom made only of sub bass
    vanished on them. This drives the lows into harmonics and adds those back between `cut` and `top` Hz, so the
    weight is heard as punch (the 'missing fundamental' trick)."""
    low = spectral(x, hi=cut)
    m = np.max(np.abs(low))
    if m <= 0:
        return x
    h = spectral(np.tanh(low / m * 3.0), lo=cut, hi=top)
    # The deepest sub (felt more than heard, and it set the peak the file is normalised to) comes down a little.
    return x - 0.45 * spectral(x, hi=55) + amount * m * h / max(np.max(np.abs(h)), 1e-9)


# ---- the sounds -----------------------------------------------------------------------------------------------

class Sounds(dict):
    """The recipes share one random stream. Reseeding it from each sound's name as it is stored means a recipe's
    randomness no longer depends on how much the recipes above it used, so editing one sound leaves the others
    exactly as they were, and a full run matches the files."""
    def __setitem__(self, name, x):
        global rng
        super().__setitem__(name, x)
        rng = np.random.default_rng(zlib.crc32(name.encode()))


def build():
    s = Sounds()
    # Guns and reloads.
    # Playtest 1: the old one boomed and smeared under rapid fire. Now a tight crack, a short punch and a
    # quick metallic action, with only a small room tail.
    crack = spectral(noise(0.012), lo=3000) * env(int(SR * 0.012), 0.0002, 0.004)
    snap = spectral(noise(0.06), lo=1200, hi=7000) * env(int(SR * 0.06), 0.0003, 0.02)
    punch = tone(0.12, 220, 90) * env(int(SR * 0.12), 0.0005, 0.04)
    body = spectral(noise(0.15), lo=400, hi=2800) * env(int(SR * 0.15), 0.0005, 0.045)
    action = click(4200, 0.03, 0.008)
    s["rifle_shoot"] = reverb(drive(mix((crack, 0, 1.4), (snap, 0, 0.9), (punch, 0, 1.0), (body, 0, 0.7), (action, 0.035, 0.18)), 3.0), room=0.25, wet=0.18)
    s["shotgun_shoot"] = mix((gunshot(boom_hz=60, body_hi=2600, tail=0.7, scale=1.5), 0, 1.0),
                             (click(1800, 0.05, 0.02), 0.32, 0.25), (click(1500, 0.06, 0.025), 0.42, 0.3))   # pump
    s["dry_fire"] = click(4200, 0.05, 0.01)
    s["mag_out"] = mix((click(3000, 0.04), 0, 1.0), (spectral(noise(0.12), lo=800, hi=4000) * bell(int(SR * 0.12), 0.3), 0.03, 0.35),
                       (click(2200, 0.05, 0.02), 0.13, 0.7))
    s["mag_in"] = mix((spectral(noise(0.08), lo=600, hi=3000) * bell(int(SR * 0.08), 0.6), 0, 0.4), (thump(0.08, 300, 150, 0.03), 0.07, 0.6),
                      (click(3200, 0.05, 0.015), 0.07, 1.0), (click(2600, 0.06, 0.02), 0.2, 0.9))
    s["weapon_switch"] = mix((click(2400, 0.05, 0.015), 0, 0.8), (spectral(noise(0.1), lo=1000, hi=5000) * bell(int(SR * 0.1)), 0.02, 0.3),
                             (click(1800, 0.06, 0.02), 0.1, 1.0))
    # Impacts.
    s["hit_world"] = mix((spectral(noise(0.09), lo=900, hi=5000) * env(int(SR * 0.09), 0.0005, 0.03), 0, 1.0),
                         (thump(0.08, 220, 110, 0.03), 0, 0.4), (tone(0.18, 3200, 2400) * env(int(SR * 0.18), 0.002, 0.07), 0.01, 0.06))
    s["hit_flesh"] = mix((sweep_lp(noise(0.16), 1800, 300) * env(int(SR * 0.16), 0.001, 0.06), 0, 1.0), (thump(0.12, 160, 70, 0.05), 0, 0.8),
                         (squelch(0.2, 300, 1000, 0.5), 0.01, 0.5))
    s["splat"] = squelch(0.4, 250, 1500)
    s["gib"] = mix((thump(0.15, 140, 60, 0.06), 0, 0.8), (spectral(noise(0.12), lo=1200, hi=6000) * env(int(SR * 0.12), 0.0005, 0.04), 0, 0.5),
                   (squelch(0.5, 200, 1200), 0.02, 1.0))
    s["creature_death"] = reverb(mix((thump(0.4, 110, 40, 0.2), 0, 1.0), (squelch(0.7, 180, 1300, 2.0), 0.0, 1.2),
                                     (sweep_lp(noise(0.8), 600, 120) * env(int(SR * 0.8), 0.02, 0.5) * (0.6 + 0.4 * tone(0.8, 9, 5)), 0.05, 0.6)),
                                 room=0.4, wet=0.2)
    # Melee.
    s["axe_swing"] = whoosh(0.32, 350, 1600, 0.45, 0.5)
    # Round 3: the blade biting in (it was a dull thud).
    s["axe_hit"] = mix((thump(0.2, 180, 70, 0.08), 0, 1.0), (steel(980, 0.07), 0.002, 0.22), (click(2800, 0.03, 0.01), 0, 0.4), (spectral(noise(0.1), lo=800, hi=6000) * env(int(SR * 0.1), 0.0005, 0.035), 0, 0.8),
                       (squelch(0.25, 300, 1100, 0.5), 0.01, 0.5))
    # Player body (a robot survivor: servos, clanks, thrusters; no voice).
    s["jump"] = mix((spectral(noise(0.14), lo=1500, hi=7000) * bell(int(SR * 0.14), 0.2), 0, 0.5), (tone(0.1, 500, 900, "tri") * env(int(SR * 0.1), 0.005, 0.05), 0, 0.25))
    # Sound review round 3: it was nearly all sub bass (silent on small speakers). A thud, a servo clank, sand crunching.
    grit = spectral(noise(0.16), lo=400, hi=3500) * env(int(SR * 0.16), 0.001, 0.05) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 90 * t(0.16))))
    s["land"] = mix((thump(0.18, 150, 60, 0.07), 0, 1.0), (grit, 0, 0.6), (steel(820, 0.05), 0.004, 0.18), (click(1600, 0.05, 0.02), 0.01, 0.3))
    s["hurt"] = mix((click(1300, 0.15, 0.06), 0, 1.0), (thump(0.15, 220, 90, 0.06), 0, 0.8),
                    (zap(0.25, 140, 90, 0.8) * 0.5, 0.02, 0.6))
    s["death"] = reverb(mix((click(900, 0.25, 0.12), 0, 1.0), (thump(0.4, 140, 40, 0.25), 0, 1.0),
                            (zap(1.1, 420, 40, 0.5), 0.05, 0.7)), room=0.5, wet=0.3)
    s["dash"] = mix((whoosh(0.28, 600, 2200, 0.25, 0.6), 0, 1.0), (sweep_lp(noise(0.2), 900, 200) * env(int(SR * 0.2), 0.003, 0.1), 0, 0.6))
    s["slide"] = spectral(noise(0.7), lo=400, hi=2600) * bell(int(SR * 0.7), 0.15) * (0.75 + 0.25 * noise(0.7) ** 2)
    # Round 3: a jet's roar in the mids and the bubbles it churns, over the old low rumble.
    s["jet_thrust"] = mix((sweep_lp(noise(0.5), 1400, 500) * bell(int(SR * 0.5), 0.15), 0, 1.0), (tone(0.5, 70, 55) * bell(int(SR * 0.5), 0.2), 0, 0.4),
                          (bandsweep(noise(0.5), 700, 1300, 0.4) * bell(int(SR * 0.5), 0.2) * 0.5, 0, 1.0),
                          *[(blub(rng.uniform(250, 420), rng.uniform(700, 1300), rng.uniform(0.03, 0.06)), rng.uniform(0.05, 0.4), 0.18) for _ in range(6)])
    s["surge"] = reverb(mix((whoosh(0.6, 300, 3000, 0.7, 0.6), 0, 1.0), (thump(0.4, 120, 40, 0.2), 0.42, 1.2),
                            (sweep_lp(noise(0.5), 3000, 300) * env(int(SR * 0.5), 0.002, 0.3), 0.42, 0.8)), room=0.4, wet=0.25)
    # Water and the dive.
    s["splash"] = mix((spectral(noise(0.5), lo=500, hi=7000) * env(int(SR * 0.5), 0.003, 0.22), 0, 1.0), (thump(0.25, 90, 40, 0.1), 0, 0.6),
                      *[(blub(rng.uniform(250, 400), rng.uniform(700, 1300), rng.uniform(0.04, 0.08)), rng.uniform(0.08, 0.45), 0.25) for _ in range(9)])
    s["swim"] = mix((sweep_lp(noise(0.45), 500, 1600) * bell(int(SR * 0.45), 0.4), 0, 0.6),
                    *[(blub(rng.uniform(200, 320), rng.uniform(500, 900), 0.06), rng.uniform(0.05, 0.35), 0.2) for _ in range(4)])
    s["bubbles"] = mix(*[(blub(rng.uniform(220, 380), rng.uniform(600, 1200), rng.uniform(0.04, 0.09)), i * 0.06 + rng.uniform(0, 0.03), rng.uniform(0.4, 1)) for i in range(7)])
    s["dive_whoosh"] = whoosh(2.4, 150, 1400, 0.85, 0.7) + spectral(noise(2.4), hi=300) * bell(int(SR * 2.4), 0.9) * 0.6
    s["dive_impact"] = reverb(mix((thump(0.8, 70, 25, 0.5), 0, 1.4), (spectral(noise(1.2), lo=200, hi=6000) * env(int(SR * 1.2), 0.002, 0.5), 0, 1.0),
                                  *[(blub(rng.uniform(150, 300), rng.uniform(400, 1000), rng.uniform(0.05, 0.12)), rng.uniform(0.2, 1.2), 0.3) for _ in range(16)]),
                              room=0.9, wet=0.35)
    # Creature attacks (no voices: wet and mechanical noises only).
    s["creature_attack"] = mix((whoosh(0.25, 300, 900, 0.5, 0.5), 0, 0.7), (squelch(0.2, 200, 900, 0.5), 0.12, 0.6))
    s["ink_throw"] = mix((sweep_lp(noise(0.25), 2500, 400) * env(int(SR * 0.25), 0.002, 0.1), 0, 0.8), (squelch(0.3, 300, 1200), 0.02, 0.8))
    s["harpoon"] = mix((spectral(pluck(220, 0.7, 0.995), hi=3500), 0, 1.0), (spectral(pluck(331, 0.5, 0.993), hi=3500), 0.005, 0.5), (whoosh(0.2, 800, 3000, 0.3), 0, 0.4))
    s["crab_snap"] = mix((click(2000, 0.06, 0.02), 0, 1.0), (click(1400, 0.08, 0.03), 0.045, 1.0), (thump(0.06, 250, 150, 0.02), 0.045, 0.4))
    s["card_throw"] = mix((whoosh(0.18, 1500, 4500, 0.3, 0.4), 0, 1.0), (click(5000, 0.02, 0.005), 0, 0.3))
    s["beam_charge"] = zap(1.2, 90, 900, 0.3) * np.linspace(0.3, 1.0, int(SR * 1.2)) + tone(1.2, 180, 1800) * bell(int(SR * 1.2), 0.9) * 0.25
    s["beam_fire"] = reverb(zap(1.0, 160, 120, 0.9) + spectral(noise(1.0), lo=1500, hi=8000) * bell(int(SR * 1.0), 0.1) * 0.4, room=0.5, wet=0.3)
    s["boss_spawn"] = reverb(mix(*[(tone(2.0, f, f * 1.5) * bell(int(SR * 2.0), 0.7) * (0.7 + 0.3 * tone(2.0, 6 + i)), 0, 0.5) for i, f in enumerate((110, 165, 220, 277))],
                                 (spectral(noise(2.0), lo=3000) * bell(int(SR * 2.0), 0.8) * 0.15, 0, 1.0)), room=1.2, wet=0.4)
    # The Kraken: the sea bed rumbling as it comes up, shots on its glass dome, the dome shattering.
    s["kraken_rise"] = reverb(mix((spectral(noise(5.0), lo=25, hi=160) * bell(int(SR * 5.0), 0.55) * (0.75 + 0.25 * tone(5.0, 7)), 0, 1.6),
                                  (spectral(noise(5.0), lo=400, hi=2500) * bell(int(SR * 5.0), 0.6) * 0.12, 0, 1.0),
                                  (thump(0.9, 60, 24, 0.6), 0.1, 1.2), (thump(0.9, 55, 22, 0.6), 3.3, 1.0),
                                  (tone(3.0, 48, 96) * bell(int(SR * 3.0), 0.8) * 0.5, 1.6, 1.0)), room=1.4, wet=0.4)
    s["glass_hit"] = mix((click(5200, 0.05, 0.02), 0, 1.0), (tone(0.25, 2350) * env(int(SR * 0.25), 0.001, 0.12) * 0.3, 0, 1.0),
                         (tone(0.25, 3720) * env(int(SR * 0.25), 0.001, 0.08) * 0.18, 0, 1.0))
    s["glass_break"] = reverb(mix((spectral(noise(0.5), lo=2500) * env(int(SR * 0.5), 0.001, 0.22), 0, 1.0),
                                  *[(click(f, 0.06, 0.03), t, 0.6) for f, t in ((6200, 0.03), (4800, 0.09), (7100, 0.16), (5300, 0.27), (6600, 0.4))],
                                  (thump(0.2, 180, 70, 0.08), 0, 0.6)), room=0.5, wet=0.3)
    # The Kraken's whirlpool: the warning tick, and the water taking you.
    s["whirl_warn"] = mix((tone(0.16, 880) * env(int(SR * 0.16), 0.002, 0.09), 0, 0.6), (tone(0.16, 1320) * env(int(SR * 0.16), 0.002, 0.06), 0, 0.3),
                          (whoosh(0.3, 500, 1400, 0.3, 0.5), 0, 0.5))
    s["whirlpool"] = reverb(mix((whoosh(2.6, 180, 900, 0.45, 0.7), 0, 1.2), (whoosh(2.6, 900, 300, 0.6, 0.5), 0.1, 0.7),
                                (spectral(noise(2.6), lo=40, hi=220) * bell(int(SR * 2.6), 0.5) * (0.7 + 0.3 * tone(2.6, 5)), 0, 1.0),
                                *[(blub(300 + 90 * i, 900 + 150 * i, 0.07), 0.2 + 0.27 * i, 0.35) for i in range(8)]), room=0.9, wet=0.35)
    # The Kraken's slam: the mouth dragging water in, and the tentacles landing.
    s["kraken_suck"] = reverb(mix((whoosh(1.1, 250, 1500, 0.85, 0.6), 0, 1.2), (spectral(noise(1.1), lo=60, hi=300) * np.linspace(0.2, 1.0, int(SR * 1.1)) ** 2, 0, 0.9),
                                  (tone(1.1, 70, 160) * np.linspace(0.1, 1.0, int(SR * 1.1)) * 0.5, 0, 1.0)), room=0.5, wet=0.25)
    s["kraken_slam"] = reverb(mix((thump(0.9, 85, 26, 0.5), 0, 1.6), (thump(0.5, 140, 50, 0.2), 0.02, 0.9),
                                  (spectral(noise(0.7), lo=150, hi=3500) * env(int(SR * 0.7), 0.002, 0.3), 0, 0.8),
                                  (squelch(0.4, 200, 900, 1.0), 0.03, 0.5)), room=1.0, wet=0.35)
    # The Kraken bursting: a deep boom, a wet tear, and bits raining down.
    s["kraken_burst"] = reverb(mix((thump(1.3, 110, 22, 0.8), 0, 1.8), (thump(0.5, 220, 60, 0.15), 0, 1.0),
                                   (spectral(noise(1.2), lo=120, hi=5000) * env(int(SR * 1.2), 0.002, 0.45), 0, 1.0),
                                   (squelch(0.7, 180, 1200, 1.5), 0.02, 0.9), (squelch(0.5, 250, 900, 1.0), 0.35, 0.5),
                                   *[(squelch(0.2, 300, 1100, 0.6), 0.5 + 0.17 * i, 0.3) for i in range(6)]), room=1.3, wet=0.4)
    # The Kraken spitting ink: a wet cough and three globs going.
    s["kraken_spit"] = reverb(mix((squelch(0.35, 300, 1500, 1.2), 0, 1.2), (whoosh(0.5, 900, 250, 0.2, 0.6), 0.02, 1.0),
                                  (thump(0.3, 150, 60, 0.12), 0, 0.9), *[(blub(260 + 70 * i, 700, 0.09), 0.08 + 0.1 * i, 0.5) for i in range(3)]), room=0.5, wet=0.25)
    # The dock before the dive (playtest 11/11): waves lapping at the pier, and gulls.
    for i in range(3):
        n = int(SR * 3.4)
        lap = spectral(noise(3.4), lo=180, hi=1700) * bell(n, 0.4 + 0.05 * i) * (0.7 + 0.3 * tone(3.4, 0.6 + 0.2 * i))
        hiss = spectral(noise(3.4), lo=2500, hi=7500) * bell(n, 0.5 + 0.05 * i) ** 2 * 0.25
        slosh = squelch(0.5, 150, 700, 0.8) * 0.35
        s[f"dock_wave_{i}"] = reverb(mix((lap, 0, 1.0), (hiss, 0.05, 1.0), (slosh, 1.2 + 0.2 * i, 1.0)), room=0.5, wet=0.25)
    for i in range(3):
        parts = []
        t0 = 0.0
        for k in range(3 + i % 2):
            f0 = 2300 + 260 * k - 140 * i
            dur = 0.28 + 0.1 * (k == 1)
            nn = int(SR * dur)
            call = tone(dur, f0 * 1.08, f0 * 0.78) * (1 + 0.25 * tone(dur, 38)) + 0.35 * tone(dur, f0 * 2.16, f0 * 1.56)
            call = call * env(nn, 0.012, dur * 0.7) + spectral(noise(dur), lo=1800, hi=5200) * env(nn, 0.01, dur * 0.5) * 0.18
            parts.append((call, t0, 0.8))
            t0 += dur + 0.07
        s[f"gull_{i}"] = reverb(mix(*parts), room=0.9, wet=0.3)
    # The ally spider's stab: a thin sharp pierce, a wet punch, and the squelch of flesh.
    for i in range(3):
        pierce = spectral(noise(0.06), lo=2200, hi=9000) * env(int(SR * 0.06), 0.0004, 0.025)
        punch = thump(0.14, 230 - 25 * i, 85, 0.05)
        wet = squelch(0.38, 200, 950, 1.7)
        pop = blub(420 + 60 * i, 1300, 0.06)
        s[f"stab_squish_{i}"] = reverb(mix((pierce, 0, 0.9), (punch, 0.0, 0.8), (wet, 0.025, 1.0), (pop, 0.2, 0.5)), room=0.14, wet=0.12)
    # The trident shooter's hits: a sharp steel pierce (a ring and a punch), the wet tear of flesh, the whine of a
    # charged shot winding up, and a tiny bubble pop.
    shing = (tone(0.22, 5200, 3900) + 0.6 * tone(0.22, 7800, 6100)) * env(int(SR * 0.22), 0.0005, 0.11)
    stab = spectral(noise(0.05), lo=3000, hi=11000) * env(int(SR * 0.05), 0.0003, 0.02)
    s["trident_pierce"] = reverb(mix((stab, 0, 1.0), (shing, 0.002, 0.45), (thump(0.16, 260, 70, 0.06), 0.0, 0.9), (click(4200, 0.03, 0.01), 0.0, 0.6)), room=0.18, wet=0.15)
    s["trident_flesh"] = reverb(mix((squelch(0.45, 180, 1100, 2.0), 0.01, 1.0), (thump(0.12, 150, 60, 0.05), 0, 0.6), (blub(360, 1200, 0.07), 0.18, 0.5), (blub(300, 900, 0.06), 0.27, 0.35)), room=0.12, wet=0.1)
    s["trident_charge"] = mix((spectral(tone(1.0, 180, 720, "saw"), hi=2600) * bell(int(SR * 1.0), 0.92) * 0.5, 0, 1.0), (tone(1.0, 360, 1440) * bell(int(SR * 1.0), 0.95) * 0.35, 0, 1.0), (chime((1568, 2093), 0.05, 0.2), 0.97, 0.7))
    # Davey's cannons: a sputtering, crackling fuse, then a deep boom with a splintery crack and a rolling tail.
    crackle = np.zeros(int(SR * 1.2))
    for at in rng.uniform(0, 1.15, 70):
        i = int(at * SR)
        c = click(rng.uniform(2500, 6000), 0.012, 0.003) * rng.uniform(0.3, 1.0)
        crackle[i:i + len(c)] += c[:len(crackle) - i]
    s["cannon_fuse"] = mix((spectral(noise(1.2), lo=2500, hi=9000) * (0.55 + 0.25 * np.sin(2 * np.pi * 13 * t(1.2))) * bell(int(SR * 1.2), 0.6) * 0.5, 0, 1.0),
                           (crackle, 0, 0.6))
    s["cannon_fire"] = reverb(drive(mix((thump(0.7, 90, 32, 0.5), 0, 1.0), (spectral(noise(0.5), hi=1800) * env(int(SR * 0.5), 0.002, 0.35), 0, 0.8),
                                        (click(1800, 0.04, 0.02), 0, 0.6)), 2.5), room=0.9, wet=0.35)
    # Davey fading away and coming back: an eerie falling (or rising) wail over a breathy whoosh.
    s["ghost_vanish"] = reverb(mix((tone(0.9, 880, 220) * (1 + 0.3 * np.sin(2 * np.pi * 7 * t(0.9))) * bell(int(SR * 0.9), 0.3) * 0.4, 0, 1.0),
                                   (whoosh(0.9, 2400, 400), 0, 0.6)), room=0.7, wet=0.4)
    s["ghost_appear"] = reverb(mix((tone(0.7, 200, 700) * (1 + 0.3 * np.sin(2 * np.pi * 9 * t(0.7))) * bell(int(SR * 0.7), 0.75) * 0.4, 0, 1.0),
                                   (whoosh(0.7, 300, 2600), 0, 0.6)), room=0.7, wet=0.4)
    s["bubble_pop"] = mix((blub(900, 2600, 0.03), 0, 1.0), (click(5000, 0.012, 0.004), 0.022, 0.35))
    # The Bubble Cannon: a breathy bloop as a bubble leaves the bell, a rising wobbly hum while a big one is blown,
    # a deep gloop as an enemy is wrapped up, a rubbery boing off a wall, and a big bright pop with a fizz of spray.
    wob = lambda sec, f0, f1, rate: tone(sec, f0, f1) * (1 + 0.35 * np.sin(2 * np.pi * rate * t(sec)))
    s["bubble_blow"] = reverb(mix((wob(0.16, 220, 620, 22) * env(int(SR * 0.16), 0.004, 0.09), 0, 1.0),
                                  (spectral(noise(0.14), lo=600, hi=3500) * bell(int(SR * 0.14), 0.2), 0, 0.35),
                                  (blub(500, 1500, 0.04), 0.1, 0.5)), room=0.15, wet=0.15)
    s["bubble_charge"] = mix((wob(0.8, 140, 420, 9) * bell(int(SR * 0.8), 0.9) * 0.6, 0, 1.0),
                             (spectral(noise(0.8), lo=400, hi=2200) * bell(int(SR * 0.8), 0.85) * 0.25, 0, 1.0),
                             (blub(700, 2000, 0.05), 0.76, 0.6))
    s["bubble_trap"] = reverb(mix((wob(0.35, 160, 90, 14) * env(int(SR * 0.35), 0.006, 0.22), 0, 1.0),
                                  (squelch(0.3, 200, 900, 0.5), 0.01, 0.45),
                                  (blub(300, 700, 0.06), 0.18, 0.5)), room=0.25, wet=0.2)
    s["bubble_bounce"] = mix((wob(0.22, 320, 180, 30) * env(int(SR * 0.22), 0.002, 0.12), 0, 1.0), (click(2400, 0.02, 0.006), 0, 0.3))
    s["bubble_burst"] = reverb(mix((blub(600, 2800, 0.05), 0, 1.0), (click(6000, 0.02, 0.006), 0.03, 0.6),
                                   (thump(0.25, 140, 50, 0.12), 0, 0.7),
                                   (spectral(noise(0.5), lo=3000, hi=9000) * env(int(SR * 0.5), 0.004, 0.3), 0.03, 0.3),
                                   *[(blub(rng.uniform(700, 1400), rng.uniform(1800, 3600), 0.025), 0.06 + i * 0.035, 0.35) for i in range(6)]),
                               room=0.35, wet=0.25)
    # MC-51's missiles and the sea mines: a fizzing launch, a deep alien boom with a ringing tail, a tink off steel.
    s["missile_launch"] = mix((whoosh(0.5, 500, 2600, 0.25), 0, 0.9), (spectral(noise(0.5), lo=2500, hi=8000) * bell(int(SR * 0.5), 0.2) * 0.25, 0, 1.0), (tone(0.45, 180, 520) * bell(int(SR * 0.45), 0.3) * 0.3, 0, 1.0))
    boom = mix((thump(0.9, 110, 28, 0.55), 0, 1.0), (sweep_lp(noise(0.9), 5000, 200) * env(int(SR * 0.9), 0.002, 0.5), 0, 0.7), (zap(0.5, 1400, 160, 0.3) * 0.35, 0.02, 1.0), (chime((392, 587, 880), 0.03, 0.5), 0.05, 0.25))
    s["missile_boom"] = reverb(drive(boom, 1.6), room=0.7, wet=0.3)
    s["mine_tink"] = reverb(mix((click(6200, 0.03, 0.01), 0, 1.0), (tone(0.5, 3100) * env(int(SR * 0.5), 0.001, 0.3) * 0.5, 0, 1.0), (tone(0.4, 4650) * env(int(SR * 0.4), 0.001, 0.2) * 0.25, 0, 1.0)), room=0.3, wet=0.2)
    # The suit failing: a klaxon, and the suit coming back.
    siren = mix(*[(tone(0.24, 880 if i % 2 == 0 else 640, shape="square") * env(int(SR * 0.24), 0.004, 0.14), i * 0.26, 0.35) for i in range(6)], (tone(1.6, 55, 38) * bell(int(SR * 1.6), 0.3) * 0.5, 0, 1.0))
    s["suit_alarm"] = reverb(spectral(siren, lo=60, hi=3500), room=0.5, wet=0.25)
    s["suit_restore"] = reverb(mix((chime((392, 523, 659, 784), 0.1, 0.45, "tri"), 0, 1.0), (zap(0.5, 200, 1400, 0.2) * 0.4, 0, 1.0), (thump(0.3, 110, 50, 0.1), 0, 0.7)), room=0.4, wet=0.2)
    # Game and UI.
    s["wave_start"] = reverb(mix((spectral(tone(1.3, 73.4, shape="saw") + tone(1.3, 110, shape="saw") * 0.7, hi=900) * env(int(SR * 1.3), 0.08, 0.9, 0.3), 0, 1.0),
                                 (thump(0.6, 90, 35, 0.4), 0, 0.8)), room=1.0, wet=0.35)
    s["wave_cleared"] = reverb(chime((523, 659, 784, 1047), 0.09, 0.6), room=0.8, wet=0.25)
    s["buy"] = chime((1319, 1760), 0.07, 0.25)
    s["heal"] = chime((523, 784, 1047), 0.06, 0.35, "tri")
    # The old deny was two raw square waves, the loudest sound in the game by far (and it clicked at the end): now a
    # softer falling two-note buzz.
    s["deny"] = reverb(mix((spectral(tone(0.13, 233, shape="tri") + 0.3 * tone(0.13, 233, shape="square"), hi=1800) * env(int(SR * 0.13), 0.004, 0.08, 0.03), 0, 1.0),
                           (spectral(tone(0.2, 175, shape="tri") + 0.3 * tone(0.2, 175, shape="square"), hi=1800) * env(int(SR * 0.2), 0.004, 0.13, 0.04), 0.13, 1.0)), room=0.2, wet=0.15)
    s["ui_click"] = click(3000, 0.025, 0.006)
    # Round 3: the heartbeat was 45-70 Hz only. Now lub-dub with a chest knock you hear on any speaker.
    knock = lambda f: mix((thump(0.12, f, f * 0.55, 0.04), 0, 0.6), (spectral(noise(0.05), lo=200, hi=900) * env(int(SR * 0.05), 0.001, 0.015), 0, 0.5))
    s["low_health"] = mix((thump(0.15, 70, 45, 0.06), 0, 1.0), (knock(150), 0, 0.8), (thump(0.18, 65, 40, 0.08), 0.22, 0.8), (knock(125), 0.22, 0.6))
    # The clang (Eel-Bot's mine borrowed it once), the boing and Pinball-Bot.
    s["magnet_clang"] = reverb(mix((thump(0.3, 160, 60, 0.12), 0, 1.0), (chime((420, 615, 980, 1330), 0.004, 0.6, "tri"), 0, 0.6), (click(5200, 0.03, 0.01), 0, 0.6)), room=0.5, wet=0.3)
    wob = tone(0.55, 180, 90) * (1 + 0.6 * np.sin(2 * np.pi * 14 * t(0.55))) * env(int(SR * 0.55), 0.003, 0.45)
    s["boing"] = reverb(wob * 0.7, room=0.3, wet=0.2)
    s["pinball_ding"] = reverb(chime((1568, 2093), 0.03, 0.35, "tri"), room=0.3, wet=0.2)
    s["flipper"] = mix((thump(0.12, 220, 90, 0.04), 0, 1.0), (click(2600, 0.03, 0.01), 0, 0.8))
    # Goo-Bot (kept last, so the sounds above don't change when these are rerun).
    s["goo_shot"] = reverb(mix((blub(700, 180, 0.1), 0, 1.0), (squelch(0.18, 400, 1600, 0.6), 0.01, 0.7), (thump(0.1, 160, 80, 0.04), 0, 0.5)), room=0.2, wet=0.15)
    # The goo sprayer's stream (a wet gush, overlapped with itself every sixth of a second) and the slam's rolling wave.
    gush = spectral(noise(0.34), lo=260, hi=2600) * env(int(SR * 0.34), 0.05, 0.22)
    s["goo_spray"] = mix((gush, 0, 0.7), (squelch(0.3, 350, 1300, 0.7), 0, 0.8), *[(blub(rng.uniform(260, 520), rng.uniform(120, 240), 0.05), 0.03 + 0.06 * i, 0.35) for i in range(4)])
    roll = spectral(noise(0.9), lo=60, hi=900) * env(int(SR * 0.9), 0.02, 0.6)
    s["goo_wave"] = reverb(mix((thump(0.5, 110, 36, 0.22), 0, 1.0), (roll, 0, 0.8), (squelch(0.8, 180, 1100, 1.4), 0.03, 0.9), *[(blub(rng.uniform(180, 420), rng.uniform(500, 900), 0.07), 0.1 + 0.07 * i, 0.4) for i in range(8)]), room=0.5, wet=0.3)
    # The Deep Diver: the porthole's flash (a charged whine snapping into a bright crack) and a cut air hose (a roaring hiss).
    whine = tone(0.25, 1200, 4200) * np.linspace(0.1, 1.0, int(SR * 0.25)) ** 2
    crack = spectral(noise(0.6), lo=1500, hi=9000) * env(int(SR * 0.6), 0.001, 0.35)
    s["diver_flash"] = reverb(mix((whine, 0, 0.5), (crack, 0.24, 1.0), (thump(0.3, 200, 60, 0.12), 0.24, 0.6)), room=0.5, wet=0.3)
    hiss = spectral(noise(1.2), lo=900, hi=7000) * env(int(SR * 1.2), 0.01, 0.9)
    s["diver_hiss"] = mix((hiss, 0, 0.9), *[(blub(rng.uniform(150, 300), rng.uniform(500, 900), 0.08), 0.1 + 0.09 * i, 0.4) for i in range(9)])
    s["goo_stick"] = mix((squelch(0.2, 250, 1100, 0.8), 0, 1.0), (blub(320, 140, 0.06), 0, 0.6))
    pop = mix((thump(0.35, 120, 40, 0.15), 0, 1.0), (squelch(0.6, 200, 1500, 1.6), 0.0, 1.1),
              *[(blub(rng.uniform(200, 500), rng.uniform(700, 1500), 0.06), 0.02 + i * 0.035, 0.4) for i in range(8)])
    s["goo_pop"] = reverb(pop, room=0.5, wet=0.3)
    jfire = mix((tone(0.3, 260, 120) * (1 + 0.5 * np.sin(2 * np.pi * 18 * t(0.3))) * env(int(SR * 0.3), 0.003, 0.22), 0, 0.8), (blub(500, 150, 0.12), 0, 1.0), (thump(0.15, 140, 60, 0.06), 0, 0.6))
    s["jelly_fire"] = reverb(jfire, room=0.25, wet=0.2)
    jb = tone(0.4, 320, 160) * (1 + 0.7 * np.sin(2 * np.pi * 22 * t(0.4))) * env(int(SR * 0.4), 0.002, 0.3)
    s["jelly_boing"] = reverb(mix((jb * 0.7, 0, 1.0), (squelch(0.15, 300, 1200, 0.5), 0, 0.5)), room=0.25, wet=0.2)
    # The sting ray (kept last, so the sounds above don't change when these are rerun): a crackling electric zap and
    # the buzzing charge before it.
    crackle = spectral(noise(0.5), lo=1800, hi=9000) * (rng.uniform(0, 1, int(SR * 0.5)) > 0.82) * env(int(SR * 0.5), 0.001, 0.3)
    s["ray_zap"] = reverb(mix((zap(0.45, 900, 220, 0.9), 0, 0.8), (crackle, 0, 0.9), (thump(0.2, 160, 60, 0.08), 0, 0.6)), room=0.35, wet=0.25)
    hum = zap(0.6, 70, 140, 0.7) * np.linspace(0.2, 1.0, int(SR * 0.6))
    fizz = spectral(noise(0.6), lo=2500, hi=8000) * np.linspace(0.0, 1.0, int(SR * 0.6)) ** 2 * 0.35
    s["ray_charge"] = reverb(mix((hum, 0, 1.0), (fizz, 0, 1.0)), room=0.3, wet=0.2)
    # The puffer bomber, the mimic octopus and the hermit crab (kept last, as above): the fuse's tick, the burst of
    # spines, a wet tentacle grab, a tentacle chopped off, and a shell cracking.
    s["puffer_tick"] = mix((tone(0.07, 1900, 1700, "tri") * env(int(SR * 0.07), 0.001, 0.05), 0, 0.8), (click(4200, 0.02, 0.008), 0, 0.5))
    spines = mix(*[(whoosh(0.25, rng.uniform(2500, 4000), rng.uniform(600, 1200), 0.3, 0.4), rng.uniform(0, 0.04), 0.4) for _ in range(5)])
    s["puffer_burst"] = reverb(mix((thump(0.4, 140, 40, 0.2), 0, 1.0), (squelch(0.35, 300, 1600, 1.2), 0, 0.9), (blub(250, 900, 0.1), 0, 0.6), (spines, 0.01, 0.8)), room=0.45, wet=0.3)
    s["octo_grab"] = reverb(mix((squelch(0.32, 200, 1300, 1.3), 0, 1.0), (thump(0.15, 120, 60, 0.06), 0, 0.7), (blub(180, 600, 0.09), 0.05, 0.6)), room=0.3, wet=0.2)
    s["octo_cut"] = reverb(mix((squelch(0.4, 350, 2200, 1.5), 0, 1.0), (click(2800, 0.03, 0.01), 0, 0.6), (blub(400, 1400, 0.08), 0.04, 0.6)), room=0.3, wet=0.2)
    crack = spectral(noise(0.3), lo=1500, hi=7000) * (rng.uniform(0, 1, int(SR * 0.3)) > 0.7) * env(int(SR * 0.3), 0.001, 0.12)
    s["shell_crack"] = reverb(mix((crack, 0, 1.0), (click(3200, 0.04, 0.02), 0, 0.8), (thump(0.12, 300, 120, 0.04), 0, 0.5)), room=0.3, wet=0.2)
    # The death sound (playtest 11/12): a sad muted trombone, womp womp womp wommmp, each note sagging flat at its
    # end, the last long and wobbling.
    def womp(f, seconds, wobble=0.0):
        n = int(SR * seconds)
        tt = t(seconds)
        sag = np.where(tt > seconds * 0.6, 1.0 - 0.06 * ((tt - seconds * 0.6) / (seconds * 0.4)) ** 2, 1.0)
        freq = f * sag * (1.0 + wobble * np.sin(2 * np.pi * 5.5 * tt) * np.clip(tt / 0.4, 0, 1))
        ph = 2 * np.pi * np.cumsum(freq) / SR
        x = 2 * ((ph / (2 * np.pi)) % 1) - 1
        wah = 300 + 1500 * bell(n, 0.25) ** 1.5
        y = np.zeros(n)
        a = 0.0
        for k in range(3):
            out = np.empty(n)
            for i in range(n):
                g = 1 - np.exp(-2 * np.pi * wah[i] / SR)
                a += g * (x[i] - a)
                out[i] = a
            x = out
        return x * env(n, 0.03, seconds * 0.9, seconds * 0.4)
    notes = [(293.7, 0.0, 0.42, 0.0), (277.2, 0.5, 0.42, 0.0), (261.6, 1.0, 0.42, 0.0), (246.9, 1.5, 1.3, 0.025)]
    s["death_womp"] = reverb(mix(*[(womp(f, d, w), st, 1.0) for f, st, d, w in notes]), room=0.5, wet=0.25)
    # Enemy calls (kept last, as above): each kind's cry when it spots a player, also its call now and then.
    def warble(seconds, f0, f1, rate, depth, shape="saw"):
        n = int(SR * seconds)
        tt = t(seconds)
        freq = np.exp(np.linspace(np.log(f0), np.log(f1), n)) * (1 + depth * np.sin(2 * np.pi * rate * tt))
        ph = 2 * np.pi * np.cumsum(freq) / SR
        x = np.sin(ph) if shape == "sine" else 2 * ((ph / (2 * np.pi)) % 1) - 1
        return x
    chit = mix(*[(click(rng.uniform(2600, 4200), 0.025, 0.006), i * 0.034 + rng.uniform(0, 0.008), rng.uniform(0.6, 1.0)) for i in range(11)])
    s["spot_crab"] = reverb(mix((chit, 0, 1.0), (spectral(noise(0.4), lo=1500, hi=5000) * bell(int(SR * 0.4), 0.3) * 0.25, 0, 1.0)), room=0.25, wet=0.2)
    # Round 3: it was almost all high hiss. A lower, throatier hiss that chatters, the chitter and a short squeal.
    hiss = spectral(noise(0.7), lo=1400, hi=6000) * env(int(SR * 0.7), 0.06, 0.55, 0.15) * (0.55 + 0.45 * np.abs(np.sin(2 * np.pi * 17 * t(0.7))))
    s["spot_spider"] = reverb(mix((hiss, 0, 0.8), (chit, 0.02, 0.8), (warble(0.3, 1700, 2300, 23, 0.04, "sine") * bell(int(SR * 0.3), 0.4) * 0.25, 0.08, 1.0)), room=0.3, wet=0.2)
    gurgle = sweep_lp(warble(0.7, 160, 260, 14, 0.25), 900, 500) * bell(int(SR * 0.7), 0.35)
    s["spot_bloober"] = reverb(mix((gurgle, 0, 1.0), (squelch(0.4, 250, 900, 0.8), 0.1, 0.5), (blub(200, 500, 0.08), 0.35, 0.5)), room=0.4, wet=0.3)
    squeal = sweep_lp(warble(0.55, 700, 1500, 9, 0.06), 4000, 2500) * bell(int(SR * 0.55), 0.6)
    s["spot_squid"] = reverb(mix((squeal, 0, 0.8), (blub(300, 1100, 0.09), 0.48, 0.5)), room=0.45, wet=0.35)
    growl = sweep_lp(warble(0.9, 70, 55, 23, 0.18) * (0.6 + 0.4 * np.abs(np.sin(2 * np.pi * 11 * t(0.9)))), 500, 260) * env(int(SR * 0.9), 0.08, 0.7, 0.25)
    s["spot_shark"] = reverb(drive(mix((growl, 0, 1.0), (thump(0.3, 90, 40, 0.15), 0, 0.5)), 2.5), room=0.45, wet=0.3)
    croak = sweep_lp(warble(0.6, 95, 70, 31, 0.3), 700, 300) * env(int(SR * 0.6), 0.02, 0.45, 0.1)
    s["spot_angler"] = reverb(drive(mix((croak, 0, 1.0), (croak[: int(SR * 0.3)], 0.42, 0.6), (blub(150, 400, 0.12), 0.05, 0.4)), 2.0), room=0.55, wet=0.4)
    s["spot_ray"] = reverb(mix((zap(0.35, 220, 420, 0.6), 0, 0.6), (crackle[: int(SR * 0.3)], 0, 0.6), (whoosh(0.5, 800, 300, 0.5, 0.5), 0, 0.5)), room=0.35, wet=0.25)
    trill = warble(0.75, 900, 650, 17, 0.05, "sine") * bell(int(SR * 0.75), 0.3) + 0.4 * warble(0.75, 1350, 975, 17, 0.05, "sine") * bell(int(SR * 0.75), 0.5)
    s["spot_mermaid"] = reverb(mix((trill, 0, 0.7),), room=0.7, wet=0.5)
    s["spot_seahorse"] = reverb(mix(*[(click(rng.uniform(1200, 1900), 0.05, 0.02), i * 0.11, 0.9) for i in range(4)], (blub(500, 1400, 0.06), 0.45, 0.5)), room=0.3, wet=0.25)
    # Areas changing over a run (kept last): the wreck's hull settling, a leviathan's moan over the Abyss, rubble.
    n = int(SR * 2.6)
    creak = warble(2.6, 58, 44, 0.7, 0.08) * (0.5 + 0.5 * np.abs(np.sin(2 * np.pi * 7 * t(2.6))) ** 3)
    scrape = bandsweep(noise(2.6), 900, 400, 0.4) * 0.25
    s["hull_groan"] = reverb(drive(sweep_lp(mix((creak, 0, 1.0), (scrape, 0, 1.0)), 700, 350) * env(n, 0.4, 2.2, 1.0), 1.8), room=0.8, wet=0.5)
    n = int(SR * 4.0)
    moan = warble(4.0, 70, 52, 0.5, 0.06, "sine") + 0.5 * warble(4.0, 140, 104, 0.5, 0.06, "sine") + 0.25 * warble(4.0, 212, 160, 0.5, 0.05, "sine")
    s["leviathan_moan"] = reverb(moan * bell(n, 0.35) ** 0.8, room=0.95, wet=0.6)
    rocks = mix(*[(thump(0.12, rng.uniform(180, 320), 80, 0.05), rng.uniform(0, 0.6), rng.uniform(0.4, 1.0)) for _ in range(9)])
    s["rock_crumble"] = reverb(mix((rocks, 0, 1.0), (spectral(noise(0.9), lo=300, hi=3000) * bell(int(SR * 0.9), 0.2) * 0.4, 0, 1.0)), room=0.6, wet=0.35)
    # The Abyss bosses (kept last): the Blind Warden and the Leviathan.
    n = int(SR * 1.6)
    shriek = warble(1.6, 520, 380, 23, 0.12) + 0.6 * warble(1.6, 1240, 900, 29, 0.1) + 0.3 * spectral(noise(1.6), lo=2000, hi=7000)
    s["warden_scream"] = reverb(drive(sweep_lp(shriek, 6000, 2200) * env(n, 0.05, 1.3, 0.5), 2.2), room=0.85, wet=0.5)
    # Round 3: a lobster claw's clap needs the hard clack of shell on shell, not only the boom.
    s["warden_clap"] = reverb(drive(mix((click(1800, 0.06, 0.03), 0, 1.0), (click(2600, 0.05, 0.012), 0, 1.0), (click(1300, 0.06, 0.02), 0.006, 0.8), (thump(0.5, 140, 40, 0.3), 0, 1.0), (spectral(noise(0.4), lo=200, hi=2500) * env(int(SR * 0.4), 0.002, 0.3), 0, 0.6)), 2.0), room=0.7, wet=0.4)
    n = int(SR * 1.2)
    s["warden_charge"] = reverb(drive(mix((sweep_lp(noise(1.2), 300, 900) * env(n, 0.1, 1.0, 0.2), 0, 1.0), (warble(1.2, 60, 90, 9, 0.2) * env(n, 0.1, 1.0, 0.2) * 0.5, 0, 1.0)), 2.0), room=0.6, wet=0.35)
    clicks = mix(*[(click(rng.uniform(900, 1600), 0.04, 0.015), i * 0.09 + rng.uniform(0, 0.02), rng.uniform(0.5, 1.0)) for i in range(14)])
    s["warden_listen"] = reverb(clicks, room=0.8, wet=0.5)
    n = int(SR * 3.0)
    roar = warble(3.0, 48, 36, 6, 0.15) + 0.6 * warble(3.0, 96, 72, 6, 0.12) + 0.4 * sweep_lp(noise(3.0), 600, 200)
    s["leviathan_roar"] = reverb(drive(sweep_lp(roar, 900, 400) * env(n, 0.2, 2.4, 0.8), 2.5), room=0.95, wet=0.55)
    n = int(SR * 2.2)
    song = warble(2.2, 180, 90, 3, 0.2, "sine") + 0.5 * warble(2.2, 360, 180, 3, 0.2, "sine") + 0.25 * warble(2.2, 540, 270, 4, 0.2, "sine")
    s["leviathan_song"] = reverb(drive(song * env(n, 0.05, 1.8, 0.4), 1.6), room=0.95, wet=0.6)
    s["leviathan_crash"] = reverb(drive(mix((thump(1.2, 90, 25, 0.9), 0, 1.0), (rocks, 0.05, 1.0), (spectral(noise(1.5), lo=80, hi=1800) * env(int(SR * 1.5), 0.005, 1.2), 0, 0.8)), 2.5), room=0.9, wet=0.45)
    n = int(SR * 2.0)
    s["leviathan_gulp"] = reverb(mix((squelch(0.6, 120, 500, 1.0), 0, 1.0), (blub(90, 260, 0.2), 0.4, 0.8), (sweep_lp(noise(2.0), 400, 150) * bell(n, 0.4) * 0.5, 0, 1.0)), room=0.5, wet=0.4)
    s["stomach_gurgle"] = reverb(mix(*[(blub(rng.uniform(80, 200), rng.uniform(300, 700), rng.uniform(0.08, 0.2)), rng.uniform(0, 1.6), rng.uniform(0.4, 1.0)) for _ in range(12)]), room=0.4, wet=0.4)
    # The Mermaid Queen (kept last): her siren song (a wordless voice through two vowel bands, an alien tritone in the
    # line, a lower voice under it), the shimmer as she charges an attack, her scream, a pearl flung, the riptide.
    def siren(notes, step, low=1.0):
        parts = []
        for i, f in enumerate(notes):
            seg = step * 1.3
            n = int(SR * seg)
            tt = t(seg)
            freq = f * low * (1 + 0.014 * np.sin(2 * np.pi * 5.5 * tt) * np.clip(tt / 0.25, 0, 1))
            ph = 2 * np.pi * np.cumsum(freq) / SR
            src = sum(np.sin(ph * k) / k ** 1.4 for k in range(1, 9))
            voiced = bandsweep(src, 760, 620, 0.3) * 0.9 + bandsweep(src, 1250, 1050, 0.22) * 0.5 + np.sin(ph) * 0.4
            parts.append((voiced * bell(n, 0.3), i * step, 1.0))
        return mix(*parts)
    line = [440.0, 523.3, 622.3, 587.3, 523.3, 739.9, 659.3, 440.0]
    song = mix((siren(line, 0.42), 0, 1.0), (siren(line, 0.42, 0.5), 0.05, 0.45), (spectral(noise(3.6), lo=3000, hi=9000) * bell(int(SR * 3.6), 0.5) * 0.04, 0, 1.0))
    s["queen_song"] = reverb(song, room=0.95, wet=0.65)
    n = int(SR * 1.1)
    shimmer = tone(1.1, 280, 1300, "sine") * 0.6 + tone(1.1, 420, 1950, "sine") * 0.3 + spectral(noise(1.1), lo=2500, hi=8000) * 0.15
    s["queen_charge"] = reverb(mix((shimmer * bell(n, 0.8), 0, 1.0), (chime([1318.5, 1661.2, 1975.5], 0.09, 0.5), 0.55, 0.4)), room=0.7, wet=0.5)
    n = int(SR * 1.8)
    cry = warble(1.8, 760, 430, 7, 0.07, "sine") + 0.6 * warble(1.8, 1140, 650, 7, 0.07) * 0.5 + 0.35 * warble(1.8, 1610, 900, 9, 0.06)
    cry = bandsweep(cry, 1400, 900, 0.6) + 0.3 * spectral(noise(1.8), lo=1800, hi=7000)
    s["queen_scream"] = reverb(drive(cry * env(n, 0.04, 1.4, 0.5), 2.0), room=0.9, wet=0.55)
    s["queen_pearl"] = reverb(mix((chime([1568.0, 2093.0], 0.03, 0.25), 0, 0.8), (whoosh(0.35, 2400, 700, 0.5), 0.02, 0.6)), room=0.4, wet=0.3)
    n = int(SR * 1.5)
    surf = sweep_lp(noise(1.5), 2600, 300) * bell(n, 0.2)
    s["queen_wave"] = reverb(drive(mix((surf, 0, 1.0), (thump(0.6, 110, 40, 0.4), 0, 0.9), (spectral(noise(1.5), lo=1500, hi=6000) * env(n, 0.05, 1.0) * 0.3, 0.1, 1.0)), 1.6), room=0.8, wet=0.45)
    # The Lighthouse Hermit (kept last): the foghorn (a deep two-tone groan, the low note a ship's horn, a rattle in the
    # brass), its wind-up, the claw slam, the lamp's hum as the beam focuses, his roar.
    def horn(seconds, f, rough=0.15):
        n = int(SR * seconds)
        tt = t(seconds)
        freq = f * (1 + 0.006 * np.sin(2 * np.pi * 4.2 * tt))
        ph = 2 * np.pi * np.cumsum(freq) / SR
        src = sum(np.sin(ph * k) / k ** 0.9 for k in range(1, 14))
        src = bandsweep(src, 520, 380, 0.5) * 0.8 + np.sin(ph) * 0.6 + rough * sweep_lp(noise(seconds), 400, 200)
        return src * env(n, 0.25, seconds * 0.7, 0.6)
    s["foghorn_blast"] = reverb(drive(mix((horn(2.6, 73.4), 0, 1.0), (horn(1.6, 55.0, 0.25), 1.2, 1.0)), 1.8), room=0.97, wet=0.6)
    n = int(SR * 2.2)
    s["foghorn_wind"] = reverb(drive(warble(2.2, 38, 70, 5, 0.1) * env(n, 0.3, 1.8, 0.2) + 0.4 * sweep_lp(noise(2.2), 200, 900) * bell(n, 0.7), 2.0), room=0.9, wet=0.5)
    s["hermit_slam"] = reverb(drive(mix((thump(1.0, 80, 22, 0.8), 0, 1.0), (rocks, 0.02, 0.9), (click(900, 0.08, 0.04), 0, 0.8), (spectral(noise(1.0), lo=100, hi=1500) * env(int(SR * 1.0), 0.003, 0.8), 0, 0.7)), 2.4), room=0.85, wet=0.45)
    n = int(SR * 1.4)
    s["lamp_focus"] = reverb(tone(1.4, 110, 880, "sine") * 0.5 * bell(n, 0.9) + tone(1.4, 165, 1320, "sine") * 0.25 * bell(n, 0.9) + 0.1 * spectral(noise(1.4), lo=3000, hi=9000) * bell(n, 0.9), room=0.7, wet=0.5)
    n = int(SR * 1.8)
    growl = warble(1.8, 70, 52, 11, 0.2) + 0.6 * warble(1.8, 140, 104, 13, 0.18) + 0.5 * sweep_lp(noise(1.8), 1200, 300)
    s["hermit_roar"] = reverb(drive(growl * env(n, 0.08, 1.4, 0.5), 2.6), room=0.9, wet=0.5)
    # Hook-Bot's harpoon shotgun and cutlass (kept last): the break-open, the shells kicked out, a shell pushed in, the
    # action snapped shut, the line's reel ratchet, the blade's swish and the jab.
    s["break_open"] = reverb(mix((click(1800, 0.05, 0.03), 0, 1.0), (click(900, 0.06, 0.05), 0.04, 0.7), (spectral(noise(0.15), lo=500, hi=3500) * bell(int(SR * 0.15), 0.3), 0.02, 0.4)), room=0.2, wet=0.2)
    s["shell_eject"] = reverb(mix((click(4200, 0.03, 0.02), 0, 0.6), (click(3600, 0.03, 0.02), 0.05, 0.5), (whoosh(0.15, 1500, 4000, 0.25), 0, 0.5), (click(5200, 0.02, 0.04), 0.28, 0.35), (click(4800, 0.02, 0.04), 0.33, 0.3)), room=0.3, wet=0.25)
    s["shell_insert"] = reverb(mix((spectral(noise(0.08), lo=700, hi=3000) * bell(int(SR * 0.08), 0.6), 0, 0.5), (thump(0.06, 420, 220, 0.03), 0.06, 0.7), (click(2600, 0.03, 0.02), 0.07, 0.6), (thump(0.06, 400, 210, 0.03), 0.16, 0.6), (click(2500, 0.03, 0.02), 0.17, 0.55)), room=0.2, wet=0.2)
    s["break_close"] = reverb(mix((thump(0.12, 260, 90, 0.06), 0, 1.0), (click(2200, 0.05, 0.04), 0, 0.9), (click(1200, 0.06, 0.05), 0.012, 0.6)), room=0.25, wet=0.25)
    s["harpoon_reel"] = reverb(mix(*[(click(2400 + 300 * (i % 3), 0.025, 0.015), i * 0.045, 0.55 + 0.1 * (i % 2)) for i in range(16)], (tone(0.75, 160, 260, "saw") * 0.12 * bell(int(SR * 0.75), 0.5), 0, 1.0)), room=0.2, wet=0.2)
    s["sword_swish"] = mix((whoosh(0.28, 600, 3200, 0.7, 0.35), 0, 1.0), (spectral(noise(0.2), lo=3000, hi=9000) * bell(int(SR * 0.2), 0.45) * 0.3, 0.04, 1.0))
    s["sword_jab"] = mix((whoosh(0.18, 1200, 3800, 0.7, 0.3), 0, 1.0), (click(3200, 0.03, 0.02), 0.12, 0.4))
    # The Hook-Bot's hook hand (redone 12/12, user's ask: the first ones were harsh, a cutlass whoosh and a steel tink): a
    # soft, low push of water past a heavy arm, a deeper shove for the lunge, and the yank: a meaty bite, a wet tug and a
    # low pull. Nothing above ~1.5 kHz, no metal ring.
    s["hook_swish"] = reverb(mix((spectral(whoosh(0.34, 160, 700, 0.55, 0.7), hi=1200), 0, 1.3), (spectral(noise(0.3), lo=90, hi=380) * bell(int(SR * 0.3), 0.5), 0.02, 0.5),
                                 *[(blub(220 + 60 * i, 520 + 80 * i, 0.05), 0.14 + 0.05 * i, 0.12) for i in range(3)]), room=0.25, wet=0.15)
    s["hook_lunge"] = reverb(mix((spectral(whoosh(0.26, 120, 600, 0.45, 0.7), hi=1000), 0, 1.3), (thump(0.14, 110, 55, 0.07), 0.12, 0.55),
                                 *[(blub(200 + 70 * i, 480 + 90 * i, 0.05), 0.16 + 0.04 * i, 0.12) for i in range(2)]), room=0.25, wet=0.15)
    s["hook_yank"] = reverb(mix((thump(0.18, 150, 55, 0.08), 0, 1.0), (spectral(squelch(0.3, 180, 900, 1.2), hi=1500), 0.01, 0.9), (spectral(whoosh(0.3, 600, 150, 0.4, 0.6), hi=1000), 0.05, 0.8)), room=0.15, wet=0.12)
    # Chef-Bot's hot oil tube (12/12): a hollow "thoonk" of the jar leaving the tube, and the burst: a glass pop, a
    # whoomp of oil catching and a long spitting sizzle.
    s["oil_tube"] = reverb(mix((thump(0.22, 180, 70, 0.1), 0, 1.2), (spectral(noise(0.18), lo=150, hi=1800) * env(int(SR * 0.18), 0.002, 0.07), 0, 0.6),
                               (tone(0.16, 320, 190) * env(int(SR * 0.16), 0.002, 0.08), 0.01, 0.35), (blub(260, 620, 0.07), 0.08, 0.2)), room=0.3, wet=0.2)
    s["oil_burst"] = reverb(mix((click(3000, 0.04, 0.03), 0, 0.7), (thump(0.5, 110, 40, 0.25), 0, 1.3), (whoosh(0.6, 200, 1600, 0.25, 0.6), 0.01, 0.9),
                                (spectral(noise(1.4), lo=2500, hi=9000) * env(int(SR * 1.4), 0.02, 0.9) * (0.6 + 0.4 * np.abs(spectral(noise(1.4), hi=30))), 0.05, 0.5)), room=0.6, wet=0.3)
    # Kraken-Bot's Siphon Gun (12/12, user's ask: the old long kraken_suck was harsh): a soft pneumatic "thwup" of a
    # dart leaving the tube, and a wet suction-cup "schlup" when one sticks.
    s["siphon_shoot"] = reverb(mix((thump(0.1, 260, 110, 0.05), 0, 0.9), (spectral(noise(0.12), lo=200, hi=1400) * env(int(SR * 0.12), 0.002, 0.05), 0, 0.6),
                                   (tone(0.08, 500, 260) * env(int(SR * 0.08), 0.001, 0.04), 0.005, 0.3), (blub(300, 700, 0.06), 0.05, 0.2)), room=0.2, wet=0.15)
    s["siphon_stick"] = reverb(mix((spectral(squelch(0.18, 200, 900, 0.8), hi=1400), 0, 0.9), (tone(0.12, 180, 420) * env(int(SR * 0.12), 0.003, 0.08), 0.02, 0.45), (thump(0.08, 140, 70, 0.04), 0, 0.5)), room=0.15, wet=0.12)
    # Eel-Bot: the Arc Lance's crackling beam, its discharge, the capacitor mines, the ride and the capstones.
    def crackle(seconds, rate=260, lo=1800, hi=9000):
        """Electric crackle: sparse sharp sparks of random size through a high band."""
        n = int(SR * seconds)
        x = np.zeros(n)
        for i in rng.integers(0, n, int(rate * seconds)):
            k = int(rng.uniform(0.0006, 0.004) * SR)
            x[i:i + k] += rng.uniform(-1, 1, len(x[i:i + k])) * np.exp(-np.arange(len(x[i:i + k])) / max(k / 4, 1)) * rng.uniform(0.3, 1.0)
        return spectral(x, lo=lo, hi=hi)
    def mains(seconds, f=82.0, rough=0.5):
        """A hot electric hum: odd harmonics with a ragged amplitude."""
        n = int(SR * seconds)
        tt = t(seconds)
        x = sum(np.sin(2 * np.pi * f * k * tt + rng.uniform(0, 6)) / k for k in (1, 3, 5, 7, 9, 11))
        jag = spectral(noise(seconds), hi=40)
        jag = 1 + rough * jag / max(np.max(np.abs(jag)), 1e-9)
        return spectral(np.tanh(x * 2.5) * jag, hi=4000)
    n = int(SR * 0.46)
    s["eel_beam"] = mix((mains(0.46, 96, 0.6) * bell(n, 0.2) * 0.55, 0, 1.0), (crackle(0.46, 320) * bell(n, 0.25), 0, 1.0),
                        (tone(0.46, 1900, 2300) * (0.5 + 0.5 * np.sin(2 * np.pi * 31 * t(0.46))) * bell(n, 0.3) * 0.05, 0, 1.0))
    s["eel_discharge"] = reverb(drive(mix((crackle(0.06, 3000, 1000, 12000) * env(int(SR * 0.06), 0.0003, 0.02), 0, 1.6),
                                          (thump(0.35, 160, 45, 0.16), 0, 1.0), (crackle(0.5, 500) * env(int(SR * 0.5), 0.002, 0.3), 0.02, 0.8),
                                          (zap(0.4, 900, 140, 0.6) * env(int(SR * 0.4), 0.002, 0.18), 0, 0.5)), 2.2), room=0.45, wet=0.25)
    s["eel_overload"] = reverb(drive(mix((mains(0.35, 70, 0.8) * np.linspace(0.2, 1, int(SR * 0.35)) ** 2, 0, 0.6),
                                         (crackle(0.08, 2500, 800) * env(int(SR * 0.08), 0.0003, 0.03), 0.33, 1.6), (thump(0.5, 130, 35, 0.25), 0.33, 1.2),
                                         (crackle(0.6, 380) * env(int(SR * 0.6), 0.003, 0.35), 0.35, 0.8)), 2.4), room=0.5, wet=0.3)
    s["eel_mine_throw"] = mix((whoosh(0.28, 500, 1900, 0.4, 0.5), 0, 0.8), (click(3600, 0.03, 0.01), 0, 0.4),
                              (tone(0.3, 600, 1500) * bell(int(SR * 0.3), 0.5) * 0.12, 0, 1.0))
    n = int(SR * 0.7)
    s["eel_mine_land"] = reverb(mix((thump(0.15, 240, 110, 0.05), 0, 1.0), (click(2200, 0.05, 0.03), 0, 0.7), (click(3400, 0.04, 0.02), 0.07, 0.4),
                                    (tone(0.7, 300, 2600) * bell(n, 0.85) * 0.3, 0.05, 1.0), (crackle(0.7, 60) * bell(n, 0.9) * 0.5, 0.05, 1.0)), room=0.3, wet=0.2)
    s["eel_pulse"] = mix((crackle(0.05, 2000, 1500) * env(int(SR * 0.05), 0.0003, 0.02), 0, 1.0),
                         (zap(0.16, 1400, 600, 0.7) * env(int(SR * 0.16), 0.001, 0.07), 0, 0.7), (mains(0.16, 120) * env(int(SR * 0.16), 0.001, 0.08) * 0.4, 0, 1.0))
    s["eel_mine_blast"] = reverb(drive(mix((thump(0.9, 110, 28, 0.5), 0, 1.4), (crackle(0.09, 2800, 700) * env(int(SR * 0.09), 0.0003, 0.03), 0, 1.5),
                                           (spectral(noise(0.9), lo=150, hi=3000) * env(int(SR * 0.9), 0.002, 0.4), 0, 0.6),
                                           (crackle(0.9, 300) * env(int(SR * 0.9), 0.005, 0.6), 0.03, 0.8)), 2.6), room=0.7, wet=0.35)
    n = int(SR * 1.8)
    rumble = spectral(noise(1.8), hi=260) * env(n, 0.04, 1.3, 0.1) * (0.7 + 0.3 * spectral(noise(1.8), hi=6) * 8)
    s["eel_thunder"] = reverb(drive(mix((crackle(0.12, 4000, 600, 14000) * env(int(SR * 0.12), 0.0002, 0.05), 0, 1.6),
                                        (rumble, 0.05, 1.3), (thump(0.6, 90, 30, 0.35), 0.02, 0.9)), 2.0), room=1.0, wet=0.35)
    n = int(SR * 0.6)
    s["eel_ride"] = reverb(mix((whoosh(0.6, 400, 4200, 0.25, 0.6), 0, 1.0), (crackle(0.6, 700) * bell(n, 0.2), 0, 0.9),
                               (mains(0.6, 110, 0.4) * bell(n, 0.15) * 0.4, 0, 1.0), (zap(0.25, 300, 2400, 0.5) * env(int(SR * 0.25), 0.002, 0.12), 0, 0.5)), room=0.3, wet=0.2)
    n = int(SR * 0.5)
    s["eel_storm"] = mix((crackle(0.5, 200) * bell(n, 0.4), 0, 1.0), (mains(0.5, 60, 0.9) * bell(n, 0.5) * 0.4, 0, 1.0))
    # Chef-Bot: the Fish Fryer's sizzle, the cook stages' timer ding, the Meat Tenderiser and spatula, the Food Truck,
    # the Flambe and the meals.
    def sizzle(seconds, rate=900):
        """Hot oil: dense tiny pops over a hiss."""
        n = int(SR * seconds)
        hissy = spectral(noise(seconds), lo=3500, hi=11000) * (0.6 + 0.4 * np.abs(spectral(noise(seconds), hi=30)) * 6)
        x = hissy * 0.35
        for i in rng.integers(0, n, int(rate * seconds)):
            k = int(rng.uniform(0.0003, 0.0018) * SR)
            x[i:i + k] += rng.uniform(-1, 1, len(x[i:i + k])) * rng.uniform(0.2, 1.0) * np.exp(-np.arange(len(x[i:i + k])) / max(k / 3, 1))
        return spectral(x, lo=1200, hi=12000)
    def spatter(seconds, rate=2600):
        """Water thrown into hot oil (user's ask 12/4): a violent crackling spit, fat pops and small ones in a rush, over steam."""
        n = int(SR * seconds)
        x = spectral(noise(seconds), lo=2500, hi=10000) * 0.3 * (0.5 + 0.5 * np.abs(spectral(noise(seconds), hi=18)) * 8)
        for i in rng.integers(0, n, int(rate * seconds)):
            k = int(rng.uniform(0.0004, 0.005) * SR)
            x[i:i + k] += rng.uniform(-1, 1, len(x[i:i + k])) * rng.uniform(0.15, 1.0) ** 2 * np.exp(-np.arange(len(x[i:i + k])) / max(k / 3, 1))
        return spectral(x, lo=500, hi=12000)
    n = int(SR * 0.62)
    def dense(x, drive=3.0):
        """Soft clipped so the crackle carries over music (12/4: only heard with the music off)."""
        return np.tanh(x / max(np.abs(x).max(), 1e-6) * drive)
    s["fry_sizzle"] = dense(mix((spatter(0.62) * (0.35 + 0.65 * bell(n, 0.35)), 0, 0.8), (sizzle(0.62, 1400) * bell(n, 0.4), 0, 0.5),
                          (spectral(noise(0.62), lo=250, hi=1200) * bell(n, 0.4) * 0.1, 0, 1.0)))
    s["fry_start"] = dense(reverb(mix((spatter(0.12, 9000) * env(int(SR * 0.12), 0.002, 0.06), 0, 1.0), (spatter(0.6, 3200) * env(int(SR * 0.6), 0.01, 0.4), 0.03, 0.9),
                                (whoosh(0.35, 400, 3000, 0.15, 0.6), 0, 0.5)), room=0.25, wet=0.2), 2.5)
    # The bosses' "get off me" (BossShove, 12/4): a low rumble rising as it winds up, then a deep boom and a rush of water.
    s["boss_shove_warn"] = mix((whoosh(0.65, 60, 420, 0.7, 0.8), 0, 0.9), (tone(0.65, 45, 90, "saw") * env(int(SR * 0.65), 0.4, 0.3) * 0.5, 0, 0.6))
    s["boss_shove"] = reverb(mix((thump(0.6, 95, 28, 0.4), 0, 1.0), (whoosh(0.7, 2400, 160, 0.08, 0.8), 0, 0.8),
                                 (spectral(noise(0.5), hi=500) * env(int(SR * 0.5), 0.003, 0.3), 0, 0.7)), room=0.4, wet=0.3)
    def ding(f, ring=0.9):
        s_ = ring + 0.05
        partial = tone(s_, f) + 0.45 * tone(s_, f * 2.76) + 0.2 * tone(s_, f * 5.4) + 0.08 * tone(s_, f * 8.9)
        return partial * env(int(SR * s_), 0.001, ring)
    s["cook_ding"] = reverb(mix((click(5000, 0.02, 0.004), 0, 0.5), (ding(1760, 0.9), 0.004, 1.0)), room=0.4, wet=0.2)
    s["mallet_swing"] = whoosh(0.4, 180, 1100, 0.55, 0.55) + spectral(noise(0.4), lo=80, hi=400) * bell(int(SR * 0.4), 0.55) * 0.3
    slap = spectral(noise(0.05), lo=500, hi=4500) * env(int(SR * 0.05), 0.0003, 0.015)
    s["mallet_smash"] = reverb(drive(mix((slap, 0, 1.4), (thump(0.3, 150, 50, 0.12), 0, 1.3), (click(700, 0.06, 0.03), 0, 0.6),
                                         (squelch(0.3, 250, 1100, 1.0), 0.01, 0.8)), 2.4), room=0.3, wet=0.2)
    scrape = bandsweep(noise(0.18), 2500, 5500, 0.3) * bell(int(SR * 0.18), 0.6)
    ring_ = (tone(0.5, 2300) + 0.5 * tone(0.5, 3550) + 0.3 * tone(0.5, 5100)) * env(int(SR * 0.5), 0.001, 0.3)
    s["spatula_flip"] = reverb(mix((scrape, 0, 0.7), (click(3000, 0.03, 0.012), 0.16, 0.9), (ring_, 0.16, 0.35), (whoosh(0.25, 700, 2600, 0.4, 0.4), 0.16, 0.8),
                                   (tone(0.3, 220, 420) * (1 + 0.5 * np.sin(2 * np.pi * 18 * t(0.3))) * env(int(SR * 0.3), 0.002, 0.2) * 0.35, 0.17, 1.0)), room=0.3, wet=0.2)
    def honk(seconds, f):
        n = int(SR * seconds)
        x = sum(np.sign(np.sin(2 * np.pi * f * k * t(seconds))) / k ** 1.3 for k in (1, 2, 3))
        return spectral(np.tanh(x * 1.5), lo=250, hi=2600) * env(n, 0.012, seconds, seconds * 0.7)
    s["truck_horn"] = reverb(mix((honk(0.16, 392) + honk(0.16, 494) * 0.8, 0, 1.0), (honk(0.34, 330) + honk(0.34, 415) * 0.8, 0.2, 1.0),
                                 (tone(0.7, 70, 110, "saw") * bell(int(SR * 0.7), 0.3) * 0.18, 0, 1.0)), room=0.5, wet=0.25)
    s["truck_hit"] = reverb(drive(mix((thump(0.35, 120, 40, 0.16), 0, 1.3), (click(1400, 0.08, 0.05), 0, 0.9),
                                      (chime((880, 1175), 0.02, 0.35, "tri"), 0.01, 0.35), (spectral(noise(0.3), lo=600, hi=5000) * env(int(SR * 0.3), 0.001, 0.1), 0, 0.6),
                                      (squelch(0.25, 300, 1000, 0.5), 0.02, 0.5)), 2.2), room=0.3, wet=0.2)
    n = int(SR * 1.1)
    fire = sweep_lp(noise(1.1), 300, 2200) * env(n, 0.03, 0.7, 0.1) + 0.5 * spectral(noise(1.1), hi=200) * env(n, 0.05, 0.8)
    s["flambe"] = reverb(drive(mix((thump(0.4, 90, 35, 0.2), 0, 1.0), (fire, 0, 1.2), (sizzle(1.0, 500) * env(int(SR * 1.0), 0.05, 0.7), 0.05, 0.5)), 1.8), room=0.6, wet=0.3)
    s["meal_drop"] = reverb(mix((ding(2350, 0.25) * 0.5, 0, 1.0), (click(4200, 0.02, 0.008), 0, 0.5), (ding(2350, 0.18) * 0.25, 0.09, 1.0)), room=0.3, wet=0.2)
    chomp = lambda: spectral(noise(0.07), lo=900, hi=6000) * env(int(SR * 0.07), 0.001, 0.03) + thump(0.07, 180, 90, 0.03) * 0.6
    s["meal_eat"] = reverb(mix((chomp(), 0, 1.0), (chomp(), 0.13, 0.8), (chomp(), 0.26, 0.7), (chime((659, 988, 1319), 0.05, 0.3, "tri"), 0.32, 0.4)), room=0.3, wet=0.2)
    n = int(SR * 0.5)
    s["grease_burn"] = mix((sizzle(0.5, 600) * bell(n, 0.4), 0, 1.0), (sweep_lp(noise(0.5), 500, 900) * bell(n, 0.5) * 0.4, 0, 1.0))
    # The sound review, round 2 (user's ask: weapons that borrowed a sound made for something else get their own).
    def spool(seconds, rate0, rate1, f=2600, vol0=1.0, vol1=0.2):
        """Line running off a reel: ratchet ticks whose rate and loudness slide."""
        n = int(SR * seconds)
        x = np.zeros(n)
        at, k = 0.0, 0
        while at < seconds:
            u = at / seconds
            c = click(f * rng.uniform(0.9, 1.1), 0.02, 0.008) * (vol0 + (vol1 - vol0) * u)
            i = int(at * SR)
            x[i:i + len(c)] += c[:n - i]
            at += 1.0 / (rate0 + (rate1 - rate0) * u)
            k += 1
        return x
    # Hook-Bot's harpoon shotgun: a deep sawn-off boom, the barbed head clanking out and the line running off.
    n = int(SR * 0.7)
    s["harpoon_shotgun"] = mix((gunshot(boom_hz=52, body_hi=2300, tail=0.55, crack=1.1, scale=1.3), 0, 1.0),
                               (steel(640, 0.14), 0.004, 0.35), (click(1700, 0.05, 0.02), 0.0, 0.5),
                               (bandsweep(noise(0.7), 3400, 1500, 0.25) * env(n, 0.01, 0.35) * 0.35, 0.03, 1.0),
                               (spool(0.65, 70, 25, 2800, 0.5, 0.1), 0.04, 0.5),
                               (spectral(pluck(98, 0.6, 0.994), hi=1800) * 0.3, 0.02, 1.0))
    s["harpoon_unhook"] = reverb(mix((click(1500, 0.06, 0.03), 0, 1.0), (steel(900, 0.1), 0.005, 0.3),
                                     (whoosh(0.18, 2200, 600, 0.3, 0.5), 0.02, 0.6), (spectral(pluck(160, 0.4, 0.99), hi=2000) * 0.3, 0.03, 1.0)), room=0.2, wet=0.15)
    # The grapple zip: a gas piston chunk, the hook out and the line zipping after it.
    s["grapple_fire"] = reverb(mix((thump(0.18, 210, 80, 0.06), 0, 1.0), (spectral(noise(0.08), lo=400, hi=3200) * env(int(SR * 0.08), 0.0005, 0.03), 0, 0.9),
                                   (steel(760, 0.1), 0.003, 0.3), (bandsweep(noise(0.45), 1500, 4800, 0.25) * bell(int(SR * 0.45), 0.3) * 0.5, 0.02, 1.0),
                                   (spool(0.45, 90, 40, 3000, 0.45, 0.1), 0.03, 0.6)), room=0.25, wet=0.2)
    # The Lantern Lure: thrown with its glass and chain rattling, it lands with a clunk and its light hums up.
    rattle = mix(*[(click(rng.uniform(2800, 4200), 0.02, 0.006), rng.uniform(0, 0.25), rng.uniform(0.2, 0.5)) for _ in range(9)])
    s["lure_throw"] = mix((whoosh(0.35, 400, 1800, 0.4, 0.5), 0, 0.8), (rattle, 0.02, 0.6), (ding(3100, 0.18) * 0.3, 0.05, 1.0), (ding(4150, 0.14) * 0.2, 0.15, 1.0))
    n = int(SR * 0.9)
    glow = sum(tone(0.9, f) / k for k, f in ((1, 220), (2, 330), (3, 440), (4, 660))) * (1 + 0.15 * np.sin(2 * np.pi * 5 * t(0.9)))
    s["lure_land"] = reverb(mix((thump(0.12, 300, 140, 0.04), 0, 1.0), (ding(2600, 0.2) * 0.4, 0.003, 1.0), (click(3000, 0.03, 0.01), 0.07, 0.3),
                                (glow * bell(n, 0.55) * 0.22, 0.05, 1.0)), room=0.4, wet=0.25)
    # Coral-Bot: the Spine Gun's dart, the Reef Seed pod, coral growing, and coral growth shattering.
    s["spine_shot"] = mix((bandsweep(noise(0.08), 3000, 6500, 0.3) * env(int(SR * 0.08), 0.0005, 0.03), 0, 1.0),
                          (tone(0.05, 950, 620) * env(int(SR * 0.05), 0.0005, 0.02), 0, 0.6), (click(5200, 0.02, 0.005), 0, 0.4),
                          (tone(0.12, 3500) * env(int(SR * 0.12), 0.001, 0.05) * 0.12, 0.004, 1.0))
    s["seed_lob"] = reverb(mix((tone(0.13, 170, 430) * env(int(SR * 0.13), 0.004, 0.07), 0, 1.0), (squelch(0.18, 300, 1000, 0.5), 0.01, 0.4),
                               (whoosh(0.25, 300, 900, 0.4, 0.5), 0.03, 0.4)), room=0.2, wet=0.15)
    n = int(SR * 1.0)
    creak = np.zeros(n)
    for _ in range(70):
        at = (rng.uniform(0, 1) ** 0.7) * 0.95
        c = click(rng.uniform(1600, 5500), 0.025, rng.uniform(0.004, 0.012)) * rng.uniform(0.2, 0.6)
        i = int(at * SR)
        creak[i:i + len(c)] += c[:n - i]
    s["coral_grow"] = reverb(mix((creak, 0, 1.0), (spectral(noise(1.0), lo=90, hi=500) * bell(n, 0.5) * 0.6, 0, 1.0),
                                 (tone(0.8, 320, 520, "tri") * bell(int(SR * 0.8), 0.7) * 0.06, 0.1, 1.0)), room=0.3, wet=0.2)
    shards = mix(*[(click(rng.uniform(2500, 6500), 0.03, 0.01), rng.uniform(0, 0.3), rng.uniform(0.3, 0.8)) for _ in range(14)])
    s["coral_shatter"] = reverb(mix((spectral(noise(0.2), lo=600, hi=5000) * env(int(SR * 0.2), 0.0005, 0.06), 0, 1.0),
                                    (thump(0.2, 200, 80, 0.07), 0, 0.9), (shards, 0.01, 0.8)), room=0.3, wet=0.2)
    # Pinball-Bot's launcher: the plunger's spring pulled back, then let go with the ball rolling up the lane.
    n = int(SR * 0.6)
    coil = tone(0.6, 150, 105, "saw") * (0.6 + 0.4 * np.sin(2 * np.pi * 14 * t(0.6)))
    s["plunger_pull"] = mix((spool(0.6, 10, 26, 2100, 0.6, 0.9), 0, 1.0), (spectral(coil, hi=1500) * bell(n, 0.6) * 0.1, 0, 1.0))
    n = int(SR * 0.6)
    roll = spectral(noise(0.6), lo=300, hi=2400) * (0.5 + 0.5 * np.sin(2 * np.pi * 38 * t(0.6))) * env(n, 0.02, 0.35)
    doing = tone(0.45, 330) * (1 + 0.4 * np.sin(2 * np.pi * 26 * t(0.45))) * env(int(SR * 0.45), 0.001, 0.2)
    s["plunger_launch"] = reverb(mix((thump(0.14, 250, 100, 0.05), 0, 1.0), (click(2000, 0.04, 0.015), 0, 0.8), (steel(1250, 0.12), 0.002, 0.3),
                                     (doing, 0.005, 0.35), (roll, 0.03, 0.55)), room=0.25, wet=0.2)
    # The trident shooter: a magic bolt, a rush of water and a shimmering ring (it used the plain harpoon twang).
    n = int(SR * 0.6)
    shimmer = sum(tone(0.6, f) * (1 + 0.3 * np.sin(2 * np.pi * (11 + k) * t(0.6))) for k, f in enumerate((2637, 3951, 5274))) * env(n, 0.002, 0.3)
    s["trident_fire"] = reverb(mix((whoosh(0.45, 500, 3200, 0.2, 0.6), 0, 1.0), (thump(0.2, 140, 55, 0.07), 0, 0.9), (shimmer * 0.16, 0.005, 1.0),
                                   (blub(300, 1100, 0.06), 0.08, 0.3), (blub(380, 1300, 0.05), 0.15, 0.25)), room=0.4, wet=0.25)
    # Energy shields (Trident-Bot's, the shield skill): a hit thrums, a break crackles and falls away.
    hum = sum(tone(0.3, 196 * k) / k for k in (1, 2, 3, 5))
    s["shield_block"] = reverb(mix((thump(0.15, 170, 70, 0.05), 0, 1.0), (hum * env(int(SR * 0.3), 0.001, 0.12) * 0.5, 0, 1.0),
                                   (tone(0.25, 2400, 900) * env(int(SR * 0.25), 0.001, 0.08) * 0.25, 0, 1.0), (click(4000, 0.02, 0.006), 0, 0.3)), room=0.3, wet=0.2)
    s["shield_break"] = reverb(mix((thump(0.25, 150, 50, 0.1), 0, 1.0), (crackle(0.4, 900) * env(int(SR * 0.4), 0.001, 0.2), 0, 0.8),
                                   (tone(0.6, 900, 140) * env(int(SR * 0.6), 0.002, 0.3) * 0.4, 0, 1.0), (shards, 0.01, 0.5)), room=0.45, wet=0.3)
    # Full Choke's slug: a heavy round zipping through (it twanged like a harpoon).
    s["slug_zip"] = mix((bandsweep(noise(0.22), 5200, 1400, 0.25) * env(int(SR * 0.22), 0.001, 0.09), 0, 1.0), (click(2400, 0.03, 0.01), 0, 0.5))
    # The Lantern Mother (wave 25 boss): a wet deep roar, the lamps snuffed, the hypnotic lure's hum, the lunge,
    # the brood spilling out, a volley of hook lines, and her veils tearing off.
    n = int(SR * 2.2)
    groan = warble(2.2, 74, 52, 5, 0.15) + 0.5 * warble(2.2, 222, 150, 7, 0.1) + 0.35 * sweep_lp(noise(2.2), 900, 250)
    s["mother_roar"] = reverb(drive(mix((sweep_lp(groan, 1400, 500) * env(n, 0.15, 1.7, 0.5), 0, 1.0), (squelch(0.6, 120, 600, 1.0), 0.1, 0.5)), 2.3), room=0.9, wet=0.5)
    n = int(SR * 1.6)
    inhale = bandsweep(noise(1.0), 400, 3200, 0.5) * np.linspace(0, 1, int(SR * 1.0)) ** 2
    fall = tone(1.6, 880, 90) * env(n, 0.01, 1.1) * 0.35
    s["mother_snuff"] = reverb(mix((inhale * 0.6, 0, 1.0), (thump(0.6, 110, 35, 0.35), 1.0, 1.0), (fall, 1.0, 1.0)), room=0.85, wet=0.5)
    n = int(SR * 3.0)
    hum = sum(tone(3.0, f) * (1 + 0.5 * np.sin(2 * np.pi * (3.1 + k * 0.7) * t(3.0))) / (k + 1) for k, f in enumerate((220, 277, 330, 440, 554)))
    s["mother_lure"] = reverb(hum * bell(n, 0.45) * 0.5, room=0.95, wet=0.6)
    n = int(SR * 1.0)
    s["mother_lunge"] = reverb(drive(mix((whoosh(0.9, 250, 1600, 0.3, 0.6), 0, 1.0), (warble(1.0, 90, 60, 8, 0.2) * env(n, 0.05, 0.7) * 0.7, 0, 1.0),
                                         (thump(0.4, 140, 45, 0.2), 0.05, 0.8)), 2.2), room=0.7, wet=0.4)
    s["mother_brood"] = reverb(mix(*[(squelch(rng.uniform(0.2, 0.4), 200, 1200, 1.0), i * 0.22 + rng.uniform(0, 0.08), rng.uniform(0.5, 1.0)) for i in range(6)],
                                   *[(blub(rng.uniform(150, 260), rng.uniform(500, 900), 0.08), rng.uniform(0, 1.4), 0.5) for _ in range(8)]), room=0.6, wet=0.4)
    whip = lambda: bandsweep(noise(0.18), 6000, 900, 0.3) * env(int(SR * 0.18), 0.001, 0.08)
    s["mother_hooks"] = reverb(mix(*[(whip(), i * 0.05 + rng.uniform(0, 0.02), rng.uniform(0.6, 1.0)) for i in range(6)], (thump(0.2, 200, 80, 0.06), 0, 0.6)), room=0.5, wet=0.3)
    n = int(SR * 1.8)
    tear = spectral(noise(1.2), lo=300, hi=4000) * (0.5 + 0.5 * np.abs(np.sin(2 * np.pi * 17 * t(1.2)))) * env(int(SR * 1.2), 0.02, 0.8)
    s["mother_unveil"] = reverb(drive(mix((tear, 0, 0.9), (crackle(1.0, 180, 900, 5000) * env(int(SR * 1.0), 0.01, 0.6), 0.1, 0.6),
                                          (groan[:n] * env(n, 0.2, 1.3) * 0.6, 0.2, 1.0)), 2.0), room=0.85, wet=0.5)
    # The pistol shrimp: the snap (a hard crack and a cavitation pop), the claw cocking, a ricochet whine, the ear ring
    # after a point blank blast or a flash, spurs jingling (the old cowboy, kept for the file), and a whistle when it spots you.
    s["shrimp_snap"] = reverb(drive(mix((click(5200, 0.02, 0.004), 0, 1.4), (spectral(noise(0.05), lo=1500, hi=9000) * env(int(SR * 0.05), 0.0002, 0.015), 0, 1.0),
                                        (blub(500, 1800, 0.05), 0.012, 0.6), (thump(0.12, 300, 120, 0.04), 0, 0.7)), 3.0), room=0.3, wet=0.2)
    s["shrimp_cock"] = mix((click(2600, 0.04, 0.012), 0, 1.0), (click(3400, 0.03, 0.008), 0.11, 0.9), (steel(1800, 0.08) * 0.3, 0.11, 1.0))
    n = int(SR * 0.7)
    s["shrimp_ricochet"] = reverb(mix((tone(0.7, 3200, 1300) * env(n, 0.001, 0.45) * 0.5, 0, 1.0), (click(4200, 0.02, 0.006), 0, 0.8)), room=0.4, wet=0.3)
    n = int(SR * 1.6)
    s["shrimp_ring"] = tone(1.6, 3800) * env(n, 0.01, 1.2) * 0.35 + tone(1.6, 3815) * env(n, 0.01, 1.2) * 0.2
    s["spur_jingle"] = mix(*[(steel(rng.uniform(3200, 4600), 0.12) * 0.4, rng.uniform(0, 0.08), rng.uniform(0.5, 1.0)) for _ in range(4)])
    n1, n2 = int(SR * 0.22), int(SR * 0.4)
    s["shrimp_whistle"] = reverb(mix((tone(0.22, 1500, 2300) * env(n1, 0.02, 0.15) * 0.5, 0, 1.0), (tone(0.4, 2300, 1400) * env(n2, 0.02, 0.3) * 0.5, 0.26, 1.0)), room=0.4, wet=0.3)
    # The Champ, the mantis shrimp boxer: the punch (a glove thud and the cavitation crack and pop of the water boiling), the
    # wind-up whoosh of a haymaker, a glove block, the ring bell it rings when it spots you, and a small crowd cheering its taunt.
    s["mantis_punch"] = reverb(drive(mix((thump(0.18, 200, 70, 0.07), 0, 1.3), (spectral(noise(0.04), lo=400, hi=3000) * env(int(SR * 0.04), 0.0003, 0.012), 0, 1.0),
                                         (click(4800, 0.02, 0.004), 0.025, 1.2), (blub(600, 2200, 0.05), 0.035, 0.8),
                                         (spectral(noise(0.25), lo=2000, hi=9000) * env(int(SR * 0.25), 0.001, 0.1), 0.03, 0.4)), 2.6), room=0.3, wet=0.2)
    s["mantis_windup"] = whoosh(0.7, 150, 900, 0.85, 0.5) + tone(0.7, 90, 160) * bell(int(SR * 0.7), 0.85) * 0.25
    s["mantis_block"] = reverb(mix((thump(0.12, 240, 110, 0.05), 0, 1.0), (spectral(noise(0.05), lo=300, hi=1800) * env(int(SR * 0.05), 0.0005, 0.02), 0, 0.8)), room=0.25, wet=0.15)
    def ringbell(f, ring=1.1):
        s_ = ring + 0.05
        return (tone(s_, f) + 0.5 * tone(s_, f * 2.41) + 0.3 * tone(s_, f * 3.9) + 0.15 * tone(s_, f * 6.1)) * env(int(SR * s_), 0.0008, ring)
    s["mantis_bell"] = reverb(mix((ringbell(1180), 0, 0.8), (click(3000, 0.02, 0.005), 0, 0.5), (ringbell(1180), 0.32, 0.7), (click(3000, 0.02, 0.005), 0.32, 0.4)), room=0.5, wet=0.3)
    n = int(SR * 1.6)
    crowd = spectral(noise(1.6), lo=300, hi=3200) * (0.7 + 0.3 * np.sin(2 * np.pi * 3.1 * t(1.6))) * bell(n, 0.25) * 0.8
    whistles = [(tone(0.35, f, f * 1.25) * env(int(SR * 0.35), 0.03, 0.2) * 0.25, rng.uniform(0.1, 1.0), 1.0) for f in rng.uniform(1400, 2400, 3)]
    s["mantis_cheer"] = reverb(mix((crowd, 0, 1.0), *whistles), room=0.7, wet=0.4)
    # The Charioteer (Atlantis): a brass fanfare when it spots you, hooves galloping in the charge, the kelp whip's crack,
    # the crash when its seahorses break loose, and its seahorses' whinny.
    def horn(f, seconds):
        n_ = int(SR * seconds)
        return sum(tone(seconds, f * k, shape="saw" if k == 1 else "sine") / k for k in (1, 2, 3)) * env(n_, 0.03, seconds * 0.7, seconds * 0.3) * 0.35
    s["chariot_horn"] = reverb(mix((horn(392, 0.18), 0, 1.0), (horn(392, 0.18), 0.2, 1.0), (horn(523, 0.55), 0.4, 1.0)), room=0.6, wet=0.35)
    s["chariot_hooves"] = reverb(mix(*[(mix((thump(0.08, rng.uniform(160, 220), 70, 0.04), 0, 1.0), (click(1400, 0.02, 0.006), 0, 0.3)), i * 0.11 + (0.035 if i % 2 else 0), rng.uniform(0.7, 1.0)) for i in range(10)]), room=0.35, wet=0.2)
    s["chariot_whip"] = reverb(mix((bandsweep(noise(0.22), 900, 5200, 0.4) * np.linspace(0, 1, int(SR * 0.22)) ** 2 * 0.6, 0, 1.0),
                                   (click(5600, 0.02, 0.003), 0.22, 1.5), (spectral(noise(0.06), lo=2500, hi=10000) * env(int(SR * 0.06), 0.0002, 0.02), 0.22, 1.0)), room=0.3, wet=0.2)
    # Hook-Bot's Whiplash (user's ask: a cool bullwhip crack, adventure film style): the lash whooshes in rising and
    # speeding up, then the tip breaks the sound barrier (a sharp N-wave snap with a hiss of air), and a slap echoes back.
    # whip_swing is the lighter lash for the swing out.
    def lash(seconds, lo, hi):
        n_ = int(SR * seconds)
        return bandsweep(noise(seconds), lo, hi, 0.5) * np.linspace(0, 1, n_) ** 3
    def snap():
        k = int(SR * 0.0012)
        nwave = np.linspace(1, -1, k) * np.hanning(k + 2)[1:-1] ** 0.3
        air = spectral(noise(0.07), lo=3000, hi=14000) * env(int(SR * 0.07), 0.0002, 0.03)
        return mix((nwave, 0, 1.6), (click(4400, 0.025, 0.004), 0, 1.1), (air, 0.0005, 0.9), (thump(0.06, 900, 300, 0.02), 0, 0.4))
    crack = mix((lash(0.26, 600, 6500), 0, 0.75), (snap(), 0.26, 1.0))
    s["whip_crack"] = reverb(mix((crack, 0, 1.0), (snap() * 0.22, 0.26 + 0.11, 1.0)), room=0.45, wet=0.3, bright=7000)
    s["whip_swing"] = reverb(mix((lash(0.2, 500, 4200), 0, 0.8), (snap() * 0.45, 0.2, 1.0)), room=0.3, wet=0.2, bright=6000)
    s["chariot_crash"] = reverb(drive(mix((thump(0.5, 140, 40, 0.3), 0, 1.0), (crackle(0.6, 400, 800, 5000) * env(int(SR * 0.6), 0.002, 0.35), 0, 0.9),
                                          *[(steel(rng.uniform(900, 1800), 0.3) * 0.35, rng.uniform(0, 0.3), 1.0) for _ in range(4)]), 2.2), room=0.55, wet=0.35)
    n = int(SR * 0.9)
    s["chariot_neigh"] = reverb(warble(0.9, 900, 520, 14, 0.18) * env(n, 0.03, 0.7) * 0.5, room=0.5, wet=0.3)
    # The Philosopher Squid: a thoughtful hum when it spots you, the question popping up, the "eureka" ding, scrolls flung.
    n = int(SR * 0.8)
    s["squid_hmm"] = reverb(warble(0.8, 150, 135, 4, 0.05) * bell(n, 0.4) * 0.6 + tone(0.8, 300, 270) * bell(n, 0.4) * 0.15, room=0.6, wet=0.35)
    s["squid_question"] = reverb(mix((tone(0.18, 500, 760) * env(int(SR * 0.18), 0.01, 0.12) * 0.5, 0, 1.0), (tone(0.3, 760, 1150) * env(int(SR * 0.3), 0.01, 0.2) * 0.5, 0.17, 1.0)), room=0.5, wet=0.3)
    s["squid_eureka"] = reverb(mix((chime((1320, 1760, 2640), 0.07, 0.8), 0, 0.9), (click(3000, 0.02, 0.005), 0, 0.4)), room=0.6, wet=0.4)
    s["squid_scroll"] = mix((bandsweep(noise(0.3), 700, 3600, 0.5) * env(int(SR * 0.3), 0.01, 0.2) * 0.6, 0, 1.0), (crackle(0.2, 600, 1500, 6000) * env(int(SR * 0.2), 0.002, 0.1), 0, 0.5))
    # The Olympian Turtle: a sporty grunt when it spots you, the discus spinning, the shot put landing, the torch roaring.
    n = int(SR * 0.45)
    s["turtle_grunt"] = reverb(drive(warble(0.45, 170, 120, 9, 0.12) * env(n, 0.02, 0.35) * 0.7, 1.8), room=0.4, wet=0.25)
    s["discus_spin"] = whoosh(0.9, 300, 1400, 0.6, 0.45) * (0.6 + 0.4 * np.abs(np.sin(2 * np.pi * 9 * t(0.9))))
    s["shotput_land"] = reverb(drive(mix((thump(0.45, 120, 35, 0.3), 0, 1.0), (crackle(0.4, 300, 300, 2500) * env(int(SR * 0.4), 0.002, 0.25), 0, 0.6)), 2.0), room=0.6, wet=0.35)
    n = int(SR * 1.0)
    s["torch_roar"] = reverb(spectral(noise(1.0), lo=150, hi=2400) * bell(n, 0.3) * (0.7 + 0.3 * np.sin(2 * np.pi * 6 * t(1.0))) * 0.7, room=0.4, wet=0.25)
    # The Whiplash slam (user's ask: its own gory boom): a meaty smack of bodies meeting, a crunch of shell and bone, a
    # big wet blast with a deep sub boom under it, then gibs splattering down and goo dripping. Last, so no other recipe's
    # seed moves.
    n = int(SR * 0.7)
    blast = sweep_lp(noise(0.7), 6500, 160) * env(n, 0.001, 0.45)
    smack = mix((thump(0.35, 170, 55, 0.12), 0, 1.0), (spectral(noise(0.06), lo=400, hi=3500) * env(int(SR * 0.06), 0.0003, 0.02), 0, 1.2))
    crunch = crackle(0.3, 420, 500, 5200) * env(int(SR * 0.3), 0.001, 0.16)
    splats = [(squelch(rng.uniform(0.14, 0.26), 220, 1600, 0.6), rng.uniform(0.28, 1.15), 0.55 * (1 - i / 10)) for i in range(8)]
    drips = [(blub(rng.uniform(250, 420), rng.uniform(700, 1100), 0.05), rng.uniform(0.6, 1.5), 0.25) for _ in range(5)]
    gore_boom = mix((smack, 0, 1.0), (thump(1.3, 85, 24, 0.85), 0.005, 1.4), (blast, 0.008, 0.9), (squelch(0.7, 180, 1900, 1.5), 0.01, 1.3),
                    (crunch, 0.01, 0.8), *splats, *drips)
    s["whip_boom"] = presence(reverb(drive(gore_boom, 1.8), room=0.75, wet=0.3), 0.8)
    # The Kraken-Bot (issue #52), after the rest so no other recipe's seed moves.
    n = int(SR * 0.32)
    s["kraken_swing"] = mix((whoosh(0.32, 260, 1500, 0.5, 0.5), 0, 1.0), (squelch(0.2, 200, 700, 0.5) * 0.4, 0.02, 1.0))
    wet = spectral(noise(0.08), lo=300, hi=3200) * env(int(SR * 0.08), 0.0003, 0.03)
    s["kraken_swat"] = reverb(drive(mix((wet, 0, 1.5), (thump(0.25, 160, 60, 0.1), 0, 1.1), (squelch(0.22, 260, 1200, 0.9), 0.005, 0.9)), 2.2), room=0.3, wet=0.2)
    s["kraken_stake"] = reverb(mix((thump(0.2, 220, 90, 0.08), 0, 1.0), (click(1800, 0.04, 0.02), 0, 0.8), (whoosh(0.35, 900, 300, 0.4, 0.4), 0.01, 0.6),
                                   (blub(300, 800, 0.08), 0.02, 0.5)), room=0.3, wet=0.2)
    rumble = sweep_lp(noise(0.9), 200, 900) * env(int(SR * 0.9), 0.01, 0.6) + spectral(noise(0.9), hi=120) * env(int(SR * 0.9), 0.02, 0.7) * 0.8
    s["kraken_erupt"] = presence(reverb(drive(mix((thump(0.6, 110, 32, 0.4), 0, 1.3), (rumble, 0, 1.0), (squelch(0.4, 150, 900, 1.2), 0.05, 0.9),
                                                   (crackle(0.4, 300, 400, 3000) * env(int(SR * 0.4), 0.002, 0.25), 0, 0.5)), 1.8), room=0.6, wet=0.3), 0.7)
    n = int(SR * 0.5)
    creak = tone(0.5, 140, 110, "saw") * (0.6 + 0.4 * np.sin(2 * np.pi * 11 * t(0.5))) * env(n, 0.04, 0.4)
    s["kraken_squeeze"] = reverb(mix((spectral(creak, lo=120, hi=1400) * 0.5, 0, 1.0), (squelch(0.45, 180, 800, 0.8), 0, 0.9)), room=0.3, wet=0.2)
    n = int(SR * 0.5)
    pop_blast = sweep_lp(noise(0.5), 7000, 300) * env(n, 0.0005, 0.25)
    s["kraken_pop"] = presence(reverb(drive(mix((click(900, 0.03, 0.02), 0, 1.0), (thump(0.4, 200, 50, 0.25), 0, 1.2), (pop_blast, 0.002, 1.0),
                                                (squelch(0.5, 220, 1800, 1.4), 0.01, 1.2),
                                                *[(squelch(rng.uniform(0.12, 0.22), 250, 1500, 0.5), rng.uniform(0.15, 0.5), 0.4) for _ in range(4)]), 2.0), room=0.5, wet=0.25), 0.8)
    s["anchor_swing"] = mix((whoosh(0.55, 120, 800, 0.6, 0.6), 0, 1.0), (spectral(noise(0.55), lo=60, hi=300) * bell(int(SR * 0.55), 0.55) * 0.4, 0, 1.0),
                            *[(steel(rng.uniform(900, 1500), 0.04) * 0.25, 0.05 + i * 0.07, 1.0) for i in range(5)])
    s["anchor_chain"] = reverb(mix(*[(mix((steel(rng.uniform(1100, 2200), 0.05), 0, 0.5), (click(rng.uniform(2500, 4000), 0.02, 0.01), 0, 0.6)), i * 0.035 + rng.uniform(0, 0.01), 1.0) for i in range(12)]),
                               room=0.3, wet=0.2)
    s["anchor_slam"] = presence(reverb(drive(mix((thump(0.5, 120, 38, 0.3), 0, 1.4), (steel(480, 0.4) * 0.5, 0, 1.0), (steel(730, 0.3) * 0.3, 0, 1.0),
                                                 (spectral(noise(0.1), lo=400, hi=4000) * env(int(SR * 0.1), 0.0003, 0.03), 0, 1.2), (squelch(0.3, 220, 1000, 0.8), 0.01, 0.7)), 2.0),
                                       room=0.45, wet=0.25), 0.8)
    s["anchor_thud"] = presence(reverb(mix((thump(0.4, 100, 35, 0.25), 0, 1.3), (steel(380, 0.25) * 0.35, 0, 1.0),
                                           (spectral(noise(0.3), lo=200, hi=1500) * env(int(SR * 0.3), 0.002, 0.15), 0, 0.6)), room=0.4, wet=0.25), 0.7)
    s["kraken_vault"] = reverb(mix((squelch(0.25, 200, 900, 1.0), 0, 1.0), (thump(0.2, 180, 70, 0.08), 0, 0.9), (whoosh(0.45, 400, 1800, 0.5, 0.4), 0.04, 0.9)), room=0.3, wet=0.2)
    # The ally spider's egg (user's ask: find a hidden egg, watch it hatch). After the rest so no other recipe's seed moves.
    beat = lambda f: mix((thump(0.22, f, f * 0.45, 0.12), 0, 1.0), (squelch(0.12, 160, 600, 0.4) * 0.35, 0, 1.0))
    s["egg_heartbeat"] = reverb(mix((beat(95), 0, 1.0), (beat(80), 0.2, 0.7), length=0.7), room=0.5, wet=0.35)
    s["egg_crack"] = reverb(mix((crackle(0.18, 520, 1500, 7000) * env(int(SR * 0.18), 0.0005, 0.1), 0, 1.0), (click(2900, 0.04, 0.015), 0, 0.9),
                                (thump(0.1, 340, 160, 0.04), 0, 0.4)), room=0.35, wet=0.25)
    s["egg_hatch"] = presence(reverb(drive(mix((crackle(0.35, 600, 900, 6500) * env(int(SR * 0.35), 0.0005, 0.2), 0, 1.0), (thump(0.3, 180, 60, 0.15), 0, 1.0),
                                                (squelch(0.45, 220, 1500, 1.0), 0.03, 0.9), *[(blub(rng.uniform(260, 420), rng.uniform(800, 1300), 0.06), 0.1 + i * 0.07, 0.4) for i in range(6)]), 1.5),
                                     room=0.45, wet=0.3), 0.6)
    trill = tone(0.4, 1500, 2300) * (0.55 + 0.45 * np.sin(2 * np.pi * 26 * t(0.4))) * bell(int(SR * 0.4), 0.3)
    s["spider_chirp"] = reverb(mix((trill * 0.6, 0, 1.0), (tone(0.18, 2600, 1900) * env(int(SR * 0.18), 0.005, 0.12) * 0.4, 0.34, 1.0)), room=0.3, wet=0.25)
    # Leaking alien barrels (#59): a drum bursting (a hollow steel bonk, a wet splash of goo) and a mob mutating.
    s["barrel_burst"] = presence(reverb(drive(mix((steel(260, 0.3) * 0.6, 0, 1.0), (thump(0.45, 140, 45, 0.3), 0, 1.2), (squelch(0.6, 180, 1300, 1.3), 0.01, 1.1),
                                                  *[(blub(rng.uniform(240, 380), rng.uniform(700, 1200), 0.07), 0.08 + i * 0.06, 0.45) for i in range(7)]), 1.6),
                                        room=0.5, wet=0.3), 0.7)
    warble = tone(0.8, 160, 520, "saw") * (0.6 + 0.4 * np.sin(2 * np.pi * 9 * t(0.8))) * bell(int(SR * 0.8), 0.6)
    s["mutate"] = reverb(mix((spectral(warble, lo=100, hi=2400) * 0.55, 0, 1.0), (squelch(0.5, 160, 900, 0.9), 0.05, 0.8), (zap(0.4, 300, 1500, 0.3) * 0.3, 0.3, 1.0)), room=0.4, wet=0.25)
    # The shrimp reworks (issues #56, #57: trash evolved, no costumes). After the rest so no other recipe's seed moves.
    # The pistol shrimp's battery: a rising electric whine as the claw charges, the flash bubble's bang (a hard crack,
    # a bright fizz and a boom), and the battery shorting out (crackling sparks and a buzzing fizzle).
    n = int(SR * 1.3)
    s["shrimp_whine"] = zap(1.3, 300, 2400, 0.25) * np.linspace(0.2, 1.0, n) * 0.6 + tone(1.3, 900, 4200) * bell(n, 0.95) * 0.25
    s["shrimp_flash"] = presence(reverb(drive(mix((click(6000, 0.02, 0.003), 0, 1.5), (thump(0.4, 180, 50, 0.2), 0, 1.2),
                                                   (spectral(noise(0.5), lo=2500, hi=11000) * env(int(SR * 0.5), 0.0005, 0.25), 0, 0.8),
                                                   (crackle(0.4, 400, 3000, 10000) * env(int(SR * 0.4), 0.001, 0.3), 0.02, 0.7)), 2.5), room=0.55, wet=0.35), 0.7)
    s["shrimp_short"] = reverb(mix((crackle(0.6, 700, 1500, 9000) * env(int(SR * 0.6), 0.001, 0.4), 0, 1.0),
                                   (zap(0.5, 220, 70, 0.9) * env(int(SR * 0.5), 0.005, 0.35), 0, 0.7), (click(3800, 0.03, 0.01), 0.15, 0.6),
                                   (click(4400, 0.03, 0.01), 0.31, 0.5)), room=0.3, wet=0.2)
    # The mantis shrimp: the eyes locking on (two quick wet clicks and a rising chirp), the bubble's second pop a beat
    # after the punch, and the sand bursting as it lunges out of its burrow.
    s["mantis_lock"] = reverb(mix((click(3000, 0.03, 0.01), 0, 0.9), (click(3600, 0.03, 0.01), 0.06, 0.9),
                                  (tone(0.18, 900, 2400) * env(int(SR * 0.18), 0.005, 0.1) * 0.5, 0.08, 1.0)), room=0.3, wet=0.2)
    s["mantis_pop"] = reverb(drive(mix((click(5600, 0.02, 0.004), 0, 1.3), (blub(700, 2600, 0.06), 0.005, 0.9),
                                       (spectral(noise(0.15), lo=2500, hi=9000) * env(int(SR * 0.15), 0.0005, 0.06), 0, 0.6)), 2.2), room=0.35, wet=0.25)
    n = int(SR * 0.7)
    s["mantis_burst"] = presence(reverb(mix((spectral(noise(0.7), lo=150, hi=2500) * env(n, 0.003, 0.4), 0, 1.0), (thump(0.3, 140, 50, 0.15), 0, 1.0),
                                            (whoosh(0.5, 300, 1400, 0.3, 0.5), 0.02, 0.6)), room=0.4, wet=0.25), 0.6)
    # The oil slick rays (issue #64): a flint struck along the tail (a gritty scrape and a shower of bright ticks), and a
    # slick catching fire (a soft whoomp and crackle). After the rest so no other recipe's seed moves.
    n = int(SR * 0.6)
    s["flint_scrape"] = reverb(mix((spectral(noise(0.6), lo=1500, hi=7000) * bell(n, 0.7) * (0.6 + 0.4 * np.sin(np.arange(n) / SR * 2 * np.pi * 23)), 0, 0.8),
                                   (crackle(0.5, 180, 3000, 11000) * np.linspace(0.3, 1.0, int(SR * 0.5)), 0.1, 0.9),
                                   (click(5200, 0.02, 0.004), 0.55, 1.0)), room=0.3, wet=0.2)
    n = int(SR * 0.9)
    s["oil_ignite"] = presence(reverb(mix((whoosh(0.6, 120, 700, 0.25, 0.6), 0, 1.0), (spectral(noise(0.9), lo=200, hi=3000) * env(n, 0.04, 0.6), 0, 0.7),
                                          (crackle(0.9, 220, 1500, 7000) * env(n, 0.05, 0.7), 0.05, 0.6)), room=0.4, wet=0.25), 0.5)
    # The garden eel's trash can lid popping open (#58): a sharp tinny clank, the lid's hollow ring, a rattle as it lands open.
    lid_ring = mix((steel(640, 0.35), 0, 1.0), (steel(1013, 0.25), 0, 0.7), (steel(1585, 0.18), 0, 0.4))
    s["can_clang"] = reverb(mix((click(4800, 0.03, 0.01), 0, 0.9), (thump(0.12, 260, 130, 0.04), 0, 0.6), (lid_ring, 0.002, 0.8),
                                (steel(760, 0.08), 0.13, 0.35), (steel(890, 0.06), 0.19, 0.2), (click(3600, 0.03, 0.01), 0.13, 0.35)), room=0.35, wet=0.3)
    # The six-pack ring snapping (issue #63): a sharp plastic pop, a stretchy creak just before, a light rattle after.
    n = int(SR * 0.35)
    s["sixpack_snap"] = reverb(mix((tone(0.12, 500, 1400) * env(int(SR * 0.12), 0.03, 0.05) * 0.35, 0, 1.0), (click(3800, 0.025, 0.006), 0.1, 1.3),
                                   (spectral(noise(0.35), lo=1800, hi=8000) * env(n, 0.0005, 0.08), 0.1, 0.7),
                                   (click(2600, 0.02, 0.008), 0.2, 0.4), (click(3100, 0.02, 0.008), 0.26, 0.3)), room=0.25, wet=0.2)
    # The bag jelly (issue #62). Wrapping a head: a crinkly plastic rustle (bursts of bright crackle) over a wet slap
    # and a rising hiss of gas filling it.
    n = int(SR * 0.9)
    crinkle = mix(*[(click(2400 + 700 * (k % 5), 0.02, 0.004), 0.02 + k * 0.045 + 0.012 * (k % 3), 0.5 - 0.02 * k) for k in range(16)])
    s["bag_wrap"] = reverb(mix((spectral(noise(0.35), lo=1500, hi=7000) * env(int(SR * 0.35), 0.005, 0.25), 0, 0.6), (crinkle, 0, 0.9),
                               (thump(0.1, 300, 150, 0.03), 0.02, 0.5),
                               (spectral(noise(0.9), lo=2500, hi=9000) * env(n, 0.5, 0.3) * 0.5, 0.1, 0.4)), room=0.2, wet=0.15)
    # Popping it: a hard bang of a burst bag, a split second of torn crackle, scraps fluttering.
    n = int(SR * 0.5)
    s["bag_pop"] = reverb(mix((spectral(noise(0.12), lo=300, hi=6000) * env(int(SR * 0.12), 0.0005, 0.035), 0, 1.0),
                              (thump(0.1, 180, 70, 0.03), 0, 0.7), (click(3000, 0.03, 0.008), 0, 0.6),
                              (mix(*[(click(2800 + 500 * (k % 4), 0.015, 0.003), 0.05 + k * 0.03, 0.35 - 0.025 * k) for k in range(10)]), 0, 0.7),
                              (spectral(noise(0.5), lo=2000, hi=8000) * env(n, 0.02, 0.3) * 0.3, 0.04, 0.4)), room=0.3, wet=0.2)
    # The drowned crew (the ship stage's skeletons): hollow bone clicks, a heap clattering down and rattling back up,
    # a wet ghostly moan, the officer's bosun's pipe, the bandleader's wavering violin, and a plate smashing.
    def bones(count, span, f_lo=1400, f_hi=3200, gain=0.6):
        return mix(*[(click(rng.uniform(f_lo, f_hi), 0.03, rng.uniform(0.006, 0.02)), rng.uniform(0, span), gain * rng.uniform(0.5, 1.0)) for _ in range(count)], length=span + 0.05)
    s["bone_rattle"] = reverb(bones(9, 0.35), room=0.35, wet=0.3)
    s["bone_collapse"] = reverb(mix((bones(26, 0.7, 900, 3000, 0.8), 0, 1.0), (thump(0.3, 150, 55, 0.15), 0, 0.8),
                                    (bones(10, 0.5, 600, 1600, 0.6), 0.25, 0.8)), room=0.4, wet=0.3)
    s["bone_reform"] = reverb(mix((bones(22, 0.9, 1000, 3400, 0.5) * np.linspace(0.3, 1.0, int(SR * 0.95))[:len(bones(22, 0.9))], 0, 1.0),
                                  (tone(0.9, 160, 420) * bell(int(SR * 0.9), 0.8) * 0.25, 0, 1.0)), room=0.5, wet=0.4)
    n = int(SR * 1.6)
    s["crew_moan"] = reverb(mix((spectral(noise(1.6), lo=200, hi=900) * bell(n, 0.4) * 0.6, 0, 1.0),
                                (tone(1.6, 140, 95, "saw") * bell(n, 0.35) * 0.18, 0, 1.0),
                                (tone(1.6, 210, 150) * bell(n, 0.45) * 0.25, 0, 1.0)), room=0.7, wet=0.5)
    pipe = np.concatenate([tone(0.35, 1700, 2300), tone(0.25, 2300, 2300), tone(0.4, 2300, 1500)])
    s["crew_whistle"] = reverb((pipe + spectral(noise(1.0), lo=1500, hi=5000)[:len(pipe)] * 0.15) * bell(len(pipe), 0.3) * 0.7, room=0.5, wet=0.35)
    notes = [440, 415, 392, 349, 330, 349, 392, 294]
    vib = []
    for k, f in enumerate(notes):
        m = int(SR * 0.32)
        x = np.arange(m) / SR
        ph = 2 * np.pi * np.cumsum(f * (1 + 0.012 * np.sin(2 * np.pi * 5.5 * x))) / SR
        saw = 2 * ((ph / (2 * np.pi)) % 1) - 1
        vib.append(spectral(saw, lo=300, hi=3500) * bell(m, 0.3))
    s["crew_violin"] = reverb(np.concatenate(vib) * 0.5, room=0.6, wet=0.45)
    s["plate_smash"] = reverb(mix((spectral(noise(0.25), lo=2500, hi=11000) * env(int(SR * 0.25), 0.0005, 0.12), 0, 0.9),
                                  (mix(*[(click(rng.uniform(3500, 7000), 0.02, 0.004), 0.01 + k * 0.025, 0.5) for k in range(8)]), 0, 0.8),
                                  (tone(0.3, 2600, 2500) * env(int(SR * 0.3), 0.001, 0.15) * 0.3, 0, 1.0)), room=0.35, wet=0.25)
    # Teammate horseplay (friendslop patch): cartoon and short, quiet enough to hear often without grating.
    def slide(seconds, f0, f1, wobble=0.015):
        n = int(SR * seconds)
        x = np.arange(n) / SR
        f = np.geomspace(f0, f1, n) * (1 + wobble * np.sin(2 * np.pi * 6 * x))
        ph = 2 * np.pi * np.cumsum(f) / SR
        return (np.sin(ph) + 0.15 * np.sin(2 * ph)) * bell(n, 0.2)
    def boing(seconds, f0, rise=1.25):
        n = int(SR * seconds)
        x = np.arange(n) / SR
        f = f0 * np.geomspace(1, rise, n) * (1 + 0.35 * np.sin(2 * np.pi * 16 * x) * np.exp(-7 * x))
        ph = 2 * np.pi * np.cumsum(f) / SR
        return spectral(np.sin(ph) + 0.3 * np.sin(2 * ph) + 0.1 * np.sin(3 * ph), hi=3000) * env(n, 0.003, seconds * 0.8)
    s["team_yoink"] = reverb(mix((slide(0.32, 420, 1500), 0, 0.55), (click(2600, 0.03, 0.01), 0.3, 0.35)), room=0.12, wet=0.12)
    s["team_fling"] = reverb(mix((slide(0.22, 600, 1700), 0, 0.5), (slide(0.38, 1700, 520), 0.2, 0.45)), room=0.15, wet=0.15)
    s["team_boing"] = reverb(boing(0.5, 190), room=0.1, wet=0.1)
    s["team_squash"] = reverb(mix((thump(0.14, 220, 70, 0.05), 0, 0.7), (squelch(0.22, 300, 1500, 1.2), 0.0, 0.5), (slide(0.3, 900, 260, 0.02), 0.03, 0.35)), room=0.1, wet=0.1)
    n = int(SR * 0.32)
    x = np.arange(n) / SR
    buzz = np.sign(np.sin(2 * np.pi * np.cumsum(110 * (1 + 0.25 * np.sin(2 * np.pi * 23 * x))) / SR))
    s["team_zap"] = mix((spectral(buzz, lo=200, hi=2600) * env(n, 0.002, 0.25) * 0.45, 0, 1.0), (zap(0.08, 2400, 900, 0.5), 0, 0.3))
    # Rebuild station: a ratchet of clicks while the arms work, a rising whirr and a cheerful ding (friendslop, #98).
    clicks = mix(*[(click(1800 + 300 * (k % 3), 0.03, 0.01), 0.06 * k, 0.35) for k in range(8)])
    s["rebuild_ding"] = reverb(mix((clicks, 0, 1.0), (slide(0.45, 300, 1200, 0.02), 0.05, 0.3), (chime([1568, 2093], step=0.07, ring=0.6), 0.5, 0.45)), room=0.18, wet=0.18)
    # Ghost drone beeps (friendslop, #99): short, soft robot chirps, each a different mood (never harsh: a downed player spams them).
    def chirp(notes, each=0.07, shape="tri", vib=0.0):
        parts = []
        for k, (f0, f1) in enumerate(notes):
            n = int(SR * each)
            x = tone(each, f0, f1, shape) * env(n, 0.004, each * 0.8)
            if vib:
                x *= 1 + vib * np.sin(2 * np.pi * 28 * np.arange(n) / SR)
            parts.append((x, k * each * 0.9, 0.5))
        return reverb(mix(*parts), room=0.12, wet=0.15)
    s["drone_beep_1"] = chirp([(900, 1400), (1400, 1100), (1100, 1800)])                        # cheery hello
    s["drone_beep_2"] = chirp([(1600, 700), (700, 500)], each=0.12, vib=0.3)                      # sad droop
    s["drone_beep_3"] = chirp([(800, 800), (1200, 1200), (800, 800), (1500, 2200)], each=0.06)    # "over here!"
    s["drone_beep_4"] = chirp([(600, 2400)], each=0.18, shape="sine", vib=0.25)                   # curious whistle up
    # Duo emotes (friendslop, #100): a crisp high five slap, and a fist bump knock with a "pshh" as the fingers blow up.
    slap = spectral(noise(0.09), lo=900, hi=5200) * env(int(SR * 0.09), 0.0008, 0.03)
    s["high_five"] = reverb(mix((slap, 0, 1.0), (tone(0.05, 260, 180) * env(int(SR * 0.05), 0.001, 0.03), 0, 0.4)), room=0.2, wet=0.25)
    knock = tone(0.08, 150, 90) * env(int(SR * 0.08), 0.001, 0.05)
    pshh = spectral(noise(0.45), lo=1500, hi=9000) * env(int(SR * 0.45), 0.05, 0.25)
    s["fist_bump"] = reverb(mix((knock, 0, 0.9), (click(2200, 0.03, 0.01), 0, 0.4), (pshh, 0.12, 0.35)), room=0.18, wet=0.2)
    # Round 3: booms that were nearly all sub bass get harmonics a small speaker can play (`presence`).
    for name, amount in {"kraken_slam": 0.96, "kraken_burst": 0.8, "cannon_fire": 0.96, "eel_mine_blast": 0.8, "hermit_slam": 0.96,
                         "warden_clap": 0.8, "mother_roar": 0.64, "spot_shark": 1, "spot_angler": 0.64,
                         "leviathan_roar": 0.64, "leviathan_moan": 0.56, "hull_groan": 0.56, "land": 0.64,
                         "low_health": 0.48, "dive_impact": 0.64, "jet_thrust": 0.48,
                         "eel_thunder": 0.64, "surge": 0.64}.items():
        s[name] = presence(s[name], amount)
    return s


if __name__ == "__main__":
    import sys
    # Pass names to rewrite only those: python Tools/godot/make_sounds.py rifle_shoot
    only = set(sys.argv[1:])
    sounds = build()
    wrote = 0
    for name, x in sounds.items():
        if name in RECORDED and name not in only:
            continue   # a real recording sits in that file (sounds/README.md): only written when asked for by name
        if not only or name in only:
            save(name, x)
            wrote += 1
    print(f"wrote {wrote} sounds to {os.path.normpath(OUT)}")
