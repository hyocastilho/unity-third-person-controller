# /// script
# requires-python = ">=3.11"
# dependencies = [
#     "numpy>=2.0.0",
#     "scipy>=1.14.0",
# ]
# ///
"""
Gerador procedural v2.1 de SFX de UI modernos, suaves e cristalinos — PrototipoMove (Unity 6).

Melhoria v2.1 (eliminação de corte seco na cauda):
  - Sem truncamento intermediário do sinal seco (as notas cristalinas oscilam continuamente
    por toda a duração do buffer até abaixo de -60 dB naturais).
  - Decaimento exponencial completo (6x–7x constantes de tempo) + cauda de difusão Velvet Noise
    estendida + envelope de fade-out progressivo em curva S (cosseno elevado suave nos 45%
    finais de cada som), fazendo o brilho desaparecer gradualmente no silêncio.
  - Fade-in Hann de 5.0 ms preservado no início e pico normalizado exatamente em -3.00 dBFS.

Pacote gerado em Assets/_Project/UI/Shared/Audio/:
  1. SFX_UI_Hover.wav      — Hover suave e cristalino (~250 ms com cauda sedosa)
  2. SFX_UI_Confirm.wav    — Clique de confirmação moderno (~720 ms com flor Maj9 e fade longo)
  3. SFX_UI_Cancel.wav     — Voltar / cancelar elegante (~560 ms com recuo aveludado suave)
  4. SFX_UI_PauseOpen.wav  — Abrir pause (~900 ms com véu aéreo e dissolução espacial longa)
  5. SFX_UI_PauseClose.wav — Fechar pause (~650 ms com retorno limpo e fade-out gradual)

Execução:
  uv run Tools/Audio/generate_ui_sfx.py
"""

from __future__ import annotations

import math
from pathlib import Path
from typing import Callable

import numpy as np
from scipy import signal
from scipy.io import wavfile

SAMPLE_RATE: int = 48_000
FADE_IN_MS: float = 5.0
TAIL_FADE_RATIO: float = 0.48
TARGET_PEAK_DBFS: float = -3.0
TARGET_PEAK_LINEAR: float = 10.0 ** (TARGET_PEAK_DBFS / 20.0)


# ---------------------------------------------------------------------------
# Primitivas DSP
# ---------------------------------------------------------------------------

def make_time(duration_s: float) -> np.ndarray:
    n = int(round(duration_s * SAMPLE_RATE))
    return np.arange(n, dtype=np.float64) / SAMPLE_RATE


def smooth_env(t: np.ndarray, attack_s: float, decay_tau_s: float) -> np.ndarray:
    """Envelope sedoso com subida cosseno elevado e cauda exponencial contínua até o fim."""
    att = np.clip(t / max(attack_s, 1e-6), 0.0, 1.0)
    att = 0.5 - 0.5 * np.cos(np.pi * att)
    dec = np.exp(-np.maximum(t - attack_s, 0.0) / max(decay_tau_s, 1e-6))
    return att * dec


def gaussian_burst(t: np.ndarray, center_s: float, sigma_s: float) -> np.ndarray:
    """Envelope gaussiano ultramacio para micro-transientes de ar/vidro."""
    return np.exp(-0.5 * ((t - center_s) / max(sigma_s, 1e-6)) ** 2)


def butter_lp(x: np.ndarray, cutoff_hz: float, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="lowpass", fs=SAMPLE_RATE, output="sos")
    return signal.sosfilt(sos, x)


def butter_hp(x: np.ndarray, cutoff_hz: float, order: int = 2) -> np.ndarray:
    sos = signal.butter(order, cutoff_hz, btype="highpass", fs=SAMPLE_RATE, output="sos")
    return signal.sosfilt(sos, x)


def butter_bp(x: np.ndarray, low_hz: float, high_hz: float, order: int = 3) -> np.ndarray:
    sos = signal.butter(order, [low_hz, high_hz], btype="bandpass", fs=SAMPLE_RATE, output="sos")
    return signal.sosfilt(sos, x)


def glass_partial(
    t: np.ndarray,
    start_s: float,
    freq_hz: float,
    decay_s: float,
    attack_s: float = 0.004,
    fm_index: float = 0.42,
    fm_ratio: float = 2.0,
    fm_decay_s: float = 0.018,
    sparkle: float = 0.10,
    pitch_start_ratio: float = 1.0,
    pitch_tau_s: float = 0.020,
) -> np.ndarray:
    """Voz cristalina FM contínua sem cortes internos."""
    lt = t - start_s
    active = lt >= 0.0
    out = np.zeros_like(t)
    if not np.any(active):
        return out

    u = lt[active]
    inst_f = freq_hz * (1.0 + (pitch_start_ratio - 1.0) * np.exp(-u / max(pitch_tau_s, 1e-6)))
    carrier_phase = 2.0 * np.pi * np.cumsum(inst_f) / SAMPLE_RATE
    mod_phase = carrier_phase * fm_ratio

    beta = fm_index * np.exp(-u / max(fm_decay_s, 1e-6))
    core = np.sin(carrier_phase + beta * np.sin(mod_phase)) * smooth_env(u, attack_s, decay_s)

    glass_hi = (
        np.sin(carrier_phase * 2.756)
        * smooth_env(u, attack_s * 0.8, decay_s * 0.26)
        * sparkle
    )
    air_oct = (
        np.sin(carrier_phase * 2.0)
        * smooth_env(u, attack_s * 1.2, decay_s * 0.48)
        * (sparkle * 0.75)
    )

    out[active] = core + glass_hi + air_oct
    return out


def swept_air_veil(
    t: np.ndarray,
    freq_start_hz: float,
    freq_end_hz: float,
    sweep_duration_s: float,
    envelope: np.ndarray,
    seed: int,
    bandwidth_ratio: float = 0.48,
    num_bands: int = 8,
) -> np.ndarray:
    """Véu de ar sedoso com varredura espectral contínua sem artefatos."""
    rng = np.random.default_rng(seed)
    noise = rng.standard_normal(len(t))

    f_min = min(freq_start_hz, freq_end_hz)
    f_max = max(freq_start_hz, freq_end_hz)
    centers = np.geomspace(f_min, f_max, num_bands)

    u = np.clip(t / max(sweep_duration_s, 1e-6), 0.0, 1.0)
    u_smooth = 0.5 - 0.5 * np.cos(np.pi * u)
    target_pos = u_smooth * (num_bands - 1) if freq_end_hz >= freq_start_hz else (1.0 - u_smooth) * (num_bands - 1)

    out = np.zeros_like(t)
    sigma_idx = 0.85
    for idx, fc in enumerate(centers):
        lo = max(80.0, fc * (1.0 - bandwidth_ratio * 0.5))
        hi = min(SAMPLE_RATE * 0.45, fc * (1.0 + bandwidth_ratio * 0.65))
        band = butter_bp(noise, lo, hi, order=2)
        rms = float(np.sqrt(np.mean(band * band))) + 1e-9
        band = band / rms * 0.25
        weight = np.exp(-0.5 * ((target_pos - idx) / sigma_idx) ** 2)
        out += band * weight

    return out * envelope


def build_velvet_ir(
    rt60_s: float,
    density_hz: float,
    damp_hz: float,
    seed: int,
    predelay_ms: float = 6.0,
) -> np.ndarray:
    """Resposta ao impulso de Velvet Noise com decaimento completo (-70 dB) e cauda sedosa."""
    rng = np.random.default_rng(seed)
    ir_len = int(round(max(rt60_s * 1.35, 0.12) * SAMPLE_RATE))
    ir = np.zeros(ir_len, dtype=np.float64)

    predelay_samp = int(round((predelay_ms / 1000.0) * SAMPLE_RATE))
    grid_step = max(1, int(round(SAMPLE_RATE / density_hz)))

    pos = predelay_samp
    while pos + grid_step < ir_len:
        offset = int(rng.integers(0, grid_step))
        idx = pos + offset
        sign = 1.0 if rng.random() >= 0.5 else -1.0
        t_sec = (idx - predelay_samp) / SAMPLE_RATE
        decay = math.exp(-6.907755 * t_sec / max(rt60_s, 1e-4))
        swell = min(1.0, t_sec / 0.010)
        ir[idx] = sign * decay * swell
        pos += grid_step

    ir = butter_lp(ir, cutoff_hz=damp_hz, order=2)
    ir = butter_hp(ir, cutoff_hz=160.0, order=1)

    # Fade-out suave no próprio IR para nunca gerar degrau de convolução
    ir_tail = max(1, int(ir_len * 0.35))
    ir_ramp = 0.5 + 0.5 * np.cos(np.pi * np.linspace(0.0, 1.0, ir_tail))
    ir[-ir_tail:] *= ir_ramp

    energy = float(np.sqrt(np.sum(ir * ir))) + 1e-12
    return ir / energy


def apply_stereo_crystal_ambience(
    dry_mono: np.ndarray,
    wet_mix: float,
    rt60_s: float,
    damp_hz: float,
    seed: int,
    predelay_ms: float = 6.0,
) -> np.ndarray:
    """Convolução estéreo Velvet Noise sobre o buffer completo (sem corte do sinal seco)."""
    ir_l = build_velvet_ir(rt60_s, density_hz=2200.0, damp_hz=damp_hz, seed=seed, predelay_ms=predelay_ms)
    ir_r = build_velvet_ir(rt60_s, density_hz=2200.0, damp_hz=damp_hz, seed=seed + 17, predelay_ms=predelay_ms + 1.4)

    wet_l = signal.fftconvolve(dry_mono, ir_l, mode="full")[: len(dry_mono)]
    wet_r = signal.fftconvolve(dry_mono, ir_r, mode="full")[: len(dry_mono)]

    left = dry_mono + wet_mix * wet_l
    right = dry_mono + wet_mix * wet_r
    return np.stack([left, right], axis=-1)


def apply_silky_fades_stereo(stereo: np.ndarray, tail_fade_ratio: float = TAIL_FADE_RATIO) -> np.ndarray:
    """
    Aplica:
      - Fade-in Hann de 5.0 ms no início (ataque cristalino sem clique).
      - Fade-out progressivo ultralongo e suave (curva cosseno elevado ao quadrado nos 48%
        finais do arquivo), fazendo o som desaparecer gradualmente até o silêncio absoluto.
    """
    n_total = stereo.shape[0]
    fade_in_samples = int(round((FADE_IN_MS / 1000.0) * SAMPLE_RATE))
    fade_out_samples = max(int(round(n_total * tail_fade_ratio)), fade_in_samples * 4)

    if fade_in_samples + fade_out_samples > n_total:
        fade_out_samples = n_total - fade_in_samples

    out = stereo.copy()

    # Fade-in de 5 ms
    in_ramp = np.linspace(0.0, 1.0, fade_in_samples, endpoint=True, dtype=np.float64)
    fade_in = (0.5 - 0.5 * np.cos(np.pi * in_ramp))[:, None]
    out[:fade_in_samples, :] *= fade_in

    # Fade-out longo e sedoso (Hann^1.5 = derivada zero tanto no início da queda quanto no silêncio final!)
    out_ramp = np.linspace(0.0, 1.0, fade_out_samples, endpoint=True, dtype=np.float64)
    fade_out_curve = (0.5 + 0.5 * np.cos(np.pi * out_ramp)) ** 1.5
    out[-fade_out_samples:, :] *= fade_out_curve[:, None]

    out[0, :] = 0.0
    out[-1, :] = 0.0
    return out


def finalize_stereo(stereo: np.ndarray, tail_fade_ratio: float = TAIL_FADE_RATIO) -> np.ndarray:
    """Remove DC, aplica HPF 30 Hz, fade-in 5 ms + fade-out longo sedoso e normaliza em -3.00 dBFS."""
    out = stereo.copy()
    for ch in range(2):
        sig = out[:, ch] - np.mean(out[:, ch])
        out[:, ch] = butter_hp(sig, cutoff_hz=30.0, order=2)

    out = apply_silky_fades_stereo(out, tail_fade_ratio=tail_fade_ratio)

    peak = float(np.max(np.abs(out)))
    if peak <= 1e-12:
        raise ValueError("Sinal estéreo sintetizado está silencioso.")
    out = out * (TARGET_PEAK_LINEAR / peak)

    out[0, :] = 0.0
    out[-1, :] = 0.0
    return out


# ---------------------------------------------------------------------------
# 5 Composições Modernas com Cauda Natural e Fade-Out Sedoso
# ---------------------------------------------------------------------------

def synth_hover() -> np.ndarray:
    """1. Hover suave (~250 ms): gota cristalina leve que dissolve suavemente no ar."""
    t = make_time(0.250)

    drop = glass_partial(
        t,
        start_s=0.002,
        freq_hz=1174.66,  # D6
        decay_s=0.036,
        attack_s=0.004,
        fm_index=0.32,
        fm_ratio=2.0,
        fm_decay_s=0.010,
        sparkle=0.11,
        pitch_start_ratio=0.96,
        pitch_tau_s=0.012,
    )
    halo = glass_partial(
        t,
        start_s=0.005,
        freq_hz=1760.00,  # A6
        decay_s=0.044,
        attack_s=0.006,
        fm_index=0.18,
        fm_ratio=2.0,
        fm_decay_s=0.009,
        sparkle=0.06,
    ) * 0.34

    rng = np.random.default_rng(1101)
    silk = butter_bp(rng.standard_normal(len(t)), 4500.0, 10500.0, order=2)
    silk = silk / (np.max(np.abs(silk)) + 1e-9)
    silk *= gaussian_burst(t, center_s=0.009, sigma_s=0.0045) * 0.22

    dry = butter_lp(drop + halo + silk, cutoff_hz=12500.0, order=2)
    stereo = apply_stereo_crystal_ambience(
        dry, wet_mix=0.25, rt60_s=0.16, damp_hz=7200.0, seed=1102, predelay_ms=4.0
    )
    return finalize_stereo(stereo, tail_fade_ratio=0.55)


def synth_confirm() -> np.ndarray:
    """2. Clique de confirmação (~720 ms): flor cristalina Dmaj9 com ressonância e fade-out longo."""
    t = make_time(0.720)

    f_sub = 165.0 + (102.0 - 165.0) * (1.0 - np.exp(-t / 0.016))
    sub_phase = 2.0 * np.pi * np.cumsum(f_sub) / SAMPLE_RATE
    sub_cushion = np.sin(sub_phase) * smooth_env(t, 0.003, 0.030) * 0.24

    rng = np.random.default_rng(2201)
    crisp = butter_bp(rng.standard_normal(len(t)), 3200.0, 11000.0, order=2)
    crisp = crisp / (np.max(np.abs(crisp)) + 1e-9)
    crisp *= gaussian_burst(t, center_s=0.006, sigma_s=0.0032) * 0.25

    n_root = glass_partial(
        t, start_s=0.002, freq_hz=587.33, decay_s=0.130, attack_s=0.004,
        fm_index=0.45, fm_ratio=2.0, fm_decay_s=0.016, sparkle=0.10, pitch_start_ratio=0.985, pitch_tau_s=0.012
    ) * 0.72
    n_fifth = glass_partial(
        t, start_s=0.011, freq_hz=880.00, decay_s=0.145, attack_s=0.005,
        fm_index=0.38, fm_ratio=2.0, fm_decay_s=0.015, sparkle=0.12
    ) * 0.68
    n_ninth = glass_partial(
        t, start_s=0.022, freq_hz=1318.51, decay_s=0.155, attack_s=0.006,
        fm_index=0.30, fm_ratio=2.0, fm_decay_s=0.014, sparkle=0.14
    ) * 0.56
    n_third_hi = glass_partial(
        t, start_s=0.032, freq_hz=1479.98, decay_s=0.150, attack_s=0.007,
        fm_index=0.22, fm_ratio=2.0, fm_decay_s=0.012, sparkle=0.11
    ) * 0.42

    dry = butter_lp(sub_cushion + crisp + n_root + n_fifth + n_ninth + n_third_hi, cutoff_hz=13500.0, order=2)
    stereo = apply_stereo_crystal_ambience(
        dry, wet_mix=0.30, rt60_s=0.36, damp_hz=6800.0, seed=2202, predelay_ms=6.0
    )
    return finalize_stereo(stereo, tail_fade_ratio=0.52)


def synth_cancel() -> np.ndarray:
    """3. Voltar / cancelar (~560 ms): recuo aveludado que desaparece gradualmente."""
    t = make_time(0.560)

    veil_env = gaussian_burst(t, center_s=0.020, sigma_s=0.014)
    veil = swept_air_veil(t, 3400.0, 1100.0, sweep_duration_s=0.075, envelope=veil_env, seed=3301) * 0.34

    f_low = 185.0 + (118.0 - 185.0) * (1.0 - np.exp(-t / 0.026))
    low_body = np.sin(2.0 * np.pi * np.cumsum(f_low) / SAMPLE_RATE) * smooth_env(t, 0.004, 0.038) * 0.22

    n1 = glass_partial(
        t, start_s=0.002, freq_hz=987.77, decay_s=0.065, attack_s=0.005,
        fm_index=0.24, fm_ratio=2.0, fm_decay_s=0.012, sparkle=0.06, pitch_start_ratio=1.015, pitch_tau_s=0.018
    ) * 0.56
    n2 = glass_partial(
        t, start_s=0.022, freq_hz=659.25, decay_s=0.110, attack_s=0.007,
        fm_index=0.18, fm_ratio=2.0, fm_decay_s=0.014, sparkle=0.05, pitch_start_ratio=1.012, pitch_tau_s=0.022
    ) * 0.78
    n_warm = glass_partial(
        t, start_s=0.026, freq_hz=440.00, decay_s=0.118, attack_s=0.009,
        fm_index=0.10, fm_ratio=2.0, fm_decay_s=0.014, sparkle=0.03
    ) * 0.38

    dry = butter_lp(veil + low_body + n1 + n2 + n_warm, cutoff_hz=8200.0, order=2)
    stereo = apply_stereo_crystal_ambience(
        dry, wet_mix=0.26, rt60_s=0.28, damp_hz=4800.0, seed=3302, predelay_ms=5.0
    )
    return finalize_stereo(stereo, tail_fade_ratio=0.52)


def synth_pause_open() -> np.ndarray:
    """4. Abrir pause (~920 ms): véu aéreo ascendente + acorde Dadd9 com dissolução espacial longa."""
    t = make_time(0.920)

    veil_env = smooth_env(t, attack_s=0.048, decay_tau_s=0.095)
    veil = swept_air_veil(t, 650.0, 4600.0, sweep_duration_s=0.175, envelope=veil_env, seed=4401) * 0.42

    pad_d4 = glass_partial(
        t, start_s=0.004, freq_hz=293.66, decay_s=0.200, attack_s=0.028,
        fm_index=0.14, fm_ratio=2.0, fm_decay_s=0.030, sparkle=0.03, pitch_start_ratio=0.97, pitch_tau_s=0.045
    ) * 0.48
    pad_a4 = glass_partial(
        t, start_s=0.014, freq_hz=440.00, decay_s=0.190, attack_s=0.024,
        fm_index=0.18, fm_ratio=2.0, fm_decay_s=0.026, sparkle=0.05, pitch_start_ratio=0.98, pitch_tau_s=0.040
    ) * 0.56
    chime_e5 = glass_partial(
        t, start_s=0.026, freq_hz=659.25, decay_s=0.180, attack_s=0.018,
        fm_index=0.28, fm_ratio=2.0, fm_decay_s=0.022, sparkle=0.09
    ) * 0.62
    shimmer_fs6 = glass_partial(
        t, start_s=0.044, freq_hz=1479.98, decay_s=0.170, attack_s=0.014,
        fm_index=0.34, fm_ratio=2.0, fm_decay_s=0.018, sparkle=0.14
    ) * 0.46
    shimmer_a6 = glass_partial(
        t, start_s=0.062, freq_hz=1760.00, decay_s=0.160, attack_s=0.014,
        fm_index=0.24, fm_ratio=2.0, fm_decay_s=0.016, sparkle=0.12
    ) * 0.34

    dry = butter_lp(veil + pad_d4 + pad_a4 + chime_e5 + shimmer_fs6 + shimmer_a6, cutoff_hz=13200.0, order=2)
    stereo = apply_stereo_crystal_ambience(
        dry, wet_mix=0.36, rt60_s=0.46, damp_hz=6400.0, seed=4402, predelay_ms=8.0
    )
    return finalize_stereo(stereo, tail_fade_ratio=0.52)


def synth_pause_close() -> np.ndarray:
    """5. Fechar pause (~660 ms): dissolução ágil com cauda cristalina suave até o silêncio."""
    t = make_time(0.660)

    veil_env = smooth_env(t, attack_s=0.018, decay_tau_s=0.070)
    veil = swept_air_veil(t, 4200.0, 550.0, sweep_duration_s=0.130, envelope=veil_env, seed=5501) * 0.42

    f_ret = 175.0 + (88.0 - 175.0) * (1.0 - np.exp(-t / 0.028))
    ret_sub = np.sin(2.0 * np.pi * np.cumsum(f_ret) / SAMPLE_RATE) * smooth_env(t, 0.006, 0.042) * 0.32

    spark = glass_partial(
        t, start_s=0.002, freq_hz=1479.98, decay_s=0.062, attack_s=0.004,
        fm_index=0.28, fm_ratio=2.0, fm_decay_s=0.012, sparkle=0.10
    ) * 0.36
    mid_hi = glass_partial(
        t, start_s=0.010, freq_hz=880.00, decay_s=0.098, attack_s=0.005,
        fm_index=0.24, fm_ratio=2.0, fm_decay_s=0.014, sparkle=0.08, pitch_start_ratio=1.015, pitch_tau_s=0.018
    ) * 0.54
    resolve = glass_partial(
        t, start_s=0.028, freq_hz=587.33, decay_s=0.135, attack_s=0.007,
        fm_index=0.18, fm_ratio=2.0, fm_decay_s=0.016, sparkle=0.06, pitch_start_ratio=1.01, pitch_tau_s=0.022
    ) * 0.72

    dry = butter_lp(veil + ret_sub + spark + mid_hi + resolve, cutoff_hz=11800.0, order=2)
    stereo = apply_stereo_crystal_ambience(
        dry, wet_mix=0.28, rt60_s=0.33, damp_hz=5600.0, seed=5502, predelay_ms=5.0
    )
    return finalize_stereo(stereo, tail_fade_ratio=0.52)


# ---------------------------------------------------------------------------
# Exportação e validação automática
# ---------------------------------------------------------------------------

def write_and_verify_wav(out_path: Path, stereo_samples: np.ndarray) -> dict[str, float | int | str]:
    """Salva WAV PCM 16-bit Estéreo 48 kHz e valida pico, bordas e suavidade da cauda."""
    pcm16 = np.clip(np.round(stereo_samples * 32767.0), -32768, 32767).astype(np.int16)
    wavfile.write(out_path, SAMPLE_RATE, pcm16)

    sr_read, data_read = wavfile.read(out_path)
    if sr_read != SAMPLE_RATE:
        raise AssertionError(f"{out_path.name}: sample rate incorreto ({sr_read} != {SAMPLE_RATE})")
    if data_read.ndim != 2 or data_read.shape[1] != 2:
        raise AssertionError(f"{out_path.name}: esperado estéreo (N, 2), obtido {data_read.shape}")
    if np.any(data_read[0] != 0) or np.any(data_read[-1] != 0):
        raise AssertionError(f"{out_path.name}: bordas não zeradas (start={data_read[0]}, end={data_read[-1]})")

    peak_linear = float(np.max(np.abs(data_read))) / 32767.0
    peak_dbfs = 20.0 * math.log10(max(peak_linear, 1e-12))
    if not (-3.05 <= peak_dbfs <= -2.95):
        raise AssertionError(f"{out_path.name}: pico fora de -3.0 dBFS ({peak_dbfs:.3f} dBFS)")

    # Verifica que os últimos 20 ms já desceram suavemente abaixo de -50 dBFS (zero corte seco!)
    tail_20ms = int(round(0.020 * sr_read))
    tail_peak = float(np.max(np.abs(data_read[-tail_20ms:]))) / 32767.0
    tail_dbfs = 20.0 * math.log10(max(tail_peak, 1e-12))
    if tail_dbfs > -50.0:
        raise AssertionError(f"{out_path.name}: cauda ainda audível nos últimos 20 ms ({tail_dbfs:.1f} dBFS)")

    return {
        "file": out_path.name,
        "sample_rate": sr_read,
        "channels": data_read.shape[1],
        "duration_ms": (data_read.shape[0] / sr_read) * 1000.0,
        "peak_dbfs": peak_dbfs,
        "tail_20ms_dbfs": tail_dbfs,
        "size_bytes": out_path.stat().st_size,
    }


def main() -> None:
    repo_root = Path(__file__).resolve().parents[2]
    output_dir = repo_root / "Assets" / "_Project" / "UI" / "Shared" / "Audio"
    output_dir.mkdir(parents=True, exist_ok=True)

    pack: list[tuple[str, Callable[[], np.ndarray]]] = [
        ("SFX_UI_Hover.wav", synth_hover),
        ("SFX_UI_Confirm.wav", synth_confirm),
        ("SFX_UI_Cancel.wav", synth_cancel),
        ("SFX_UI_PauseOpen.wav", synth_pause_open),
        ("SFX_UI_PauseClose.wav", synth_pause_close),
    ]

    print(f"Gerando pacote v2.1 (fade-out longo e sedoso) em: {output_dir}")
    for filename, synth_fn in pack:
        samples = synth_fn()
        stats = write_and_verify_wav(output_dir / filename, samples)
        print(
            f"  [OK] {stats['file']:<22} | {stats['sample_rate']} Hz | "
            f"{stats['duration_ms']:6.1f} ms | pico: {stats['peak_dbfs']:+.2f} dBFS | "
            f"cauda final 20ms: {stats['tail_20ms_dbfs']:6.1f} dBFS | {stats['size_bytes']:,} bytes"
        )


if __name__ == "__main__":
    main()
