// ============================================================================
// AudioManager — Nhạc nền (BGM) & 4 hiệu ứng âm thanh SFX (GDD mục 16.1)
// Ưu tiên phát tệp .wav thật (/audio/bgm.wav & sfx-*.wav), tự động dự phòng
// Web Audio API ngũ cung nếu trình duyệt chặn/thiếu tệp; lưu bền vững localStorage.
// ============================================================================

export type SfxKey = 'sfx-dice' | 'sfx-build' | 'sfx-flood' | 'sfx-win';

export interface AudioSettings {
  bgmEnabled: boolean;
  bgmVolume: number;
  sfxEnabled: boolean;
  sfxVolume: number;
  mutedSfx: Record<SfxKey, boolean>;
}

const AUDIO_STORAGE_KEY = 'langnghe.audio.v1';

const BGM_WAV_URL = '/audio/bgm.wav';
const SFX_WAV_URLS: Record<SfxKey, string> = {
  'sfx-dice': '/audio/sfx-dice.wav',
  'sfx-build': '/audio/sfx-build.wav',
  'sfx-flood': '/audio/sfx-flood.wav',
  'sfx-win': '/audio/sfx-win.wav',
};

const DEFAULT_AUDIO_SETTINGS: AudioSettings = {
  bgmEnabled: false,
  bgmVolume: 0.35,
  sfxEnabled: true,
  sfxVolume: 0.7,
  mutedSfx: {
    'sfx-dice': false,
    'sfx-build': false,
    'sfx-flood': false,
    'sfx-win': false,
  },
};

function clampVolume(value: unknown, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback;
  return Math.min(1, Math.max(0, value));
}

function hydrateAudioSettings(): AudioSettings {
  if (typeof window === 'undefined' || !window.localStorage) {
    return {
      ...DEFAULT_AUDIO_SETTINGS,
      mutedSfx: { ...DEFAULT_AUDIO_SETTINGS.mutedSfx },
    };
  }
  try {
    const raw = window.localStorage.getItem(AUDIO_STORAGE_KEY);
    if (!raw) {
      return {
        ...DEFAULT_AUDIO_SETTINGS,
        mutedSfx: { ...DEFAULT_AUDIO_SETTINGS.mutedSfx },
      };
    }
    const parsed = JSON.parse(raw) as Partial<AudioSettings>;
    return {
      bgmEnabled:
        typeof parsed.bgmEnabled === 'boolean'
          ? parsed.bgmEnabled
          : DEFAULT_AUDIO_SETTINGS.bgmEnabled,
      bgmVolume: clampVolume(parsed.bgmVolume, DEFAULT_AUDIO_SETTINGS.bgmVolume),
      sfxEnabled:
        typeof parsed.sfxEnabled === 'boolean'
          ? parsed.sfxEnabled
          : DEFAULT_AUDIO_SETTINGS.sfxEnabled,
      sfxVolume: clampVolume(parsed.sfxVolume, DEFAULT_AUDIO_SETTINGS.sfxVolume),
      mutedSfx: {
        'sfx-dice':
          typeof parsed.mutedSfx?.['sfx-dice'] === 'boolean'
            ? parsed.mutedSfx['sfx-dice']
            : false,
        'sfx-build':
          typeof parsed.mutedSfx?.['sfx-build'] === 'boolean'
            ? parsed.mutedSfx['sfx-build']
            : false,
        'sfx-flood':
          typeof parsed.mutedSfx?.['sfx-flood'] === 'boolean'
            ? parsed.mutedSfx['sfx-flood']
            : false,
        'sfx-win':
          typeof parsed.mutedSfx?.['sfx-win'] === 'boolean'
            ? parsed.mutedSfx['sfx-win']
            : false,
      },
    };
  } catch (err) {
    console.warn('[AudioManager] Failed to hydrate audio settings from localStorage:', err);
    return {
      ...DEFAULT_AUDIO_SETTINGS,
      mutedSfx: { ...DEFAULT_AUDIO_SETTINGS.mutedSfx },
    };
  }
}

class AudioManagerImpl {
  private ctx: AudioContext | null = null;
  private bgmAudio: HTMLAudioElement | null = null;
  private bgmTimer: number | null = null;
  private settings: AudioSettings = hydrateAudioSettings();

  private persistSettings(): void {
    if (typeof window === 'undefined' || !window.localStorage) return;
    try {
      window.localStorage.setItem(AUDIO_STORAGE_KEY, JSON.stringify(this.settings));
    } catch (err) {
      console.warn('[AudioManager] Failed to persist audio settings to localStorage:', err);
    }
  }

  private ensureContext(): AudioContext | null {
    if (typeof window === 'undefined') return null;
    if (!this.ctx) {
      const Ctx =
        window.AudioContext ||
        (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
      if (Ctx) this.ctx = new Ctx();
    }
    if (this.ctx && this.ctx.state === 'suspended') {
      void this.ctx.resume();
    }
    return this.ctx;
  }

  public getSettings(): AudioSettings {
    return {
      ...this.settings,
      mutedSfx: { ...this.settings.mutedSfx },
    };
  }

  public updateSettings(partial: Partial<AudioSettings>): AudioSettings {
    this.settings = {
      ...this.settings,
      ...partial,
      mutedSfx: partial.mutedSfx
        ? { ...this.settings.mutedSfx, ...partial.mutedSfx }
        : this.settings.mutedSfx,
    };
    this.persistSettings();

    if (this.bgmAudio) {
      this.bgmAudio.volume = clampVolume(this.settings.bgmVolume, 0.35);
    }

    if (this.settings.bgmEnabled) {
      this.startBgmLoop();
    } else {
      this.stopBgmLoop();
    }
    return this.getSettings();
  }

  private playTone(
    freq: number,
    duration: number,
    type: OscillatorType,
    gainPeak: number,
    delay = 0
  ) {
    const ctx = this.ensureContext();
    if (!ctx) return;
    const now = ctx.currentTime + delay;
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = type;
    osc.frequency.setValueAtTime(freq, now);
    gain.gain.setValueAtTime(0.0001, now);
    gain.gain.exponentialRampToValueAtTime(Math.max(0.001, gainPeak), now + 0.02);
    gain.gain.exponentialRampToValueAtTime(0.0001, now + duration);
    osc.connect(gain);
    gain.connect(ctx.destination);
    osc.start(now);
    osc.stop(now + duration + 0.03);
  }

  private playSynthSfx(key: SfxKey) {
    const vol = this.settings.sfxVolume * 0.22;
    switch (key) {
      case 'sfx-dice':
        this.playTone(320, 0.06, 'triangle', vol, 0);
        this.playTone(460, 0.06, 'triangle', vol, 0.07);
        this.playTone(390, 0.08, 'triangle', vol * 0.9, 0.14);
        break;
      case 'sfx-build':
        this.playTone(220, 0.09, 'sine', vol, 0);
        this.playTone(330, 0.12, 'triangle', vol * 0.85, 0.06);
        break;
      case 'sfx-flood':
        this.playTone(170, 0.25, 'sawtooth', vol * 0.45, 0);
        this.playTone(130, 0.35, 'sine', vol * 0.7, 0.12);
        break;
      case 'sfx-win':
        [523.25, 587.33, 659.25, 783.99, 1046.5].forEach((f, idx) => {
          this.playTone(f, 0.24, 'triangle', vol * 0.9, idx * 0.09);
        });
        break;
    }
  }

  public playSfx(key: SfxKey) {
    if (!this.settings.sfxEnabled || this.settings.mutedSfx[key]) return;
    if (typeof Audio !== 'undefined') {
      try {
        const audio = new Audio(SFX_WAV_URLS[key]);
        audio.volume = clampVolume(this.settings.sfxVolume, 0.7);
        const playPromise = audio.play();
        if (playPromise && typeof playPromise.catch === 'function') {
          playPromise.catch((err) => {
            console.warn(`[AudioManager] WAV SFX fallback (${key}):`, err);
            this.playSynthSfx(key);
          });
        }
        return;
      } catch (err) {
        console.warn(`[AudioManager] WAV SFX init fallback (${key}):`, err);
      }
    }
    this.playSynthSfx(key);
  }

  private startSynthBgmLoop() {
    if (this.bgmTimer !== null) return;
    const pentatonic = [261.63, 293.66, 329.63, 392.0, 440.0, 523.25, 440.0, 392.0];
    let step = 0;
    this.bgmTimer = window.setInterval(() => {
      if (!this.settings.bgmEnabled) return;
      const note = pentatonic[step % pentatonic.length];
      this.playTone(note, 0.65, 'sine', this.settings.bgmVolume * 0.07);
      step++;
    }, 950);
  }

  private startBgmLoop() {
    if (typeof Audio !== 'undefined') {
      try {
        if (!this.bgmAudio) {
          this.bgmAudio = new Audio(BGM_WAV_URL);
          this.bgmAudio.loop = true;
        }
        this.bgmAudio.volume = clampVolume(this.settings.bgmVolume, 0.35);
        const playPromise = this.bgmAudio.play();
        if (playPromise && typeof playPromise.catch === 'function') {
          playPromise.catch((err) => {
            console.warn('[AudioManager] WAV BGM fallback to pentatonic synth:', err);
            this.startSynthBgmLoop();
          });
        }
        return;
      } catch (err) {
        console.warn('[AudioManager] WAV BGM init fallback:', err);
      }
    }
    this.startSynthBgmLoop();
  }

  private stopBgmLoop() {
    if (this.bgmAudio) {
      this.bgmAudio.pause();
    }
    if (this.bgmTimer !== null) {
      window.clearInterval(this.bgmTimer);
      this.bgmTimer = null;
    }
  }
}

export const audioManager = new AudioManagerImpl();
