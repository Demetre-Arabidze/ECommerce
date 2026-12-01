import { TestBed } from '@angular/core/testing';
import { ThemeService } from './theme.service';

describe('ThemeService', () => {
  const originalMatchMedia = Object.getOwnPropertyDescriptor(window, 'matchMedia');
  const preferenceEvents = new EventTarget();
  let darkSystem = false;

  beforeEach(() => {
    darkSystem = false;
    localStorage.removeItem('nexora-theme');
    Object.defineProperty(window, 'matchMedia', {
      configurable: true,
      value: vi.fn(() => ({
        get matches() {
          return darkSystem;
        },
        addEventListener: preferenceEvents.addEventListener.bind(preferenceEvents),
        removeEventListener: preferenceEvents.removeEventListener.bind(preferenceEvents),
      })),
    });
  });

  afterEach(() => {
    TestBed.resetTestingModule();
    vi.restoreAllMocks();
    localStorage.removeItem('nexora-theme');
    document.documentElement.removeAttribute('data-theme');
    if (originalMatchMedia) {
      Object.defineProperty(window, 'matchMedia', originalMatchMedia);
    } else {
      Reflect.deleteProperty(window, 'matchMedia');
    }
  });

  it('applies the system theme and reacts to changes before the user chooses a theme', () => {
    darkSystem = true;
    const theme = TestBed.inject(ThemeService);
    TestBed.tick();

    expect(theme.theme()).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');

    darkSystem = false;
    preferenceEvents.dispatchEvent(new Event('change'));
    TestBed.tick();

    expect(theme.theme()).toBe('light');
    expect(document.documentElement.dataset['theme']).toBe('light');
    expect(localStorage.getItem('nexora-theme')).toBeNull();
  });

  it('restores a saved choice and keeps it when the system preference changes', () => {
    darkSystem = true;
    localStorage.setItem('nexora-theme', 'light');
    const theme = TestBed.inject(ThemeService);
    TestBed.tick();

    expect(theme.theme()).toBe('light');
    expect(document.documentElement.dataset['theme']).toBe('light');

    for (const preference of [false, true]) {
      darkSystem = preference;
      preferenceEvents.dispatchEvent(new Event('change'));
    }

    expect(theme.theme()).toBe('light');
    expect(localStorage.getItem('nexora-theme')).toBe('light');
  });

  it('persists a toggle and applies the selected theme to the document', () => {
    const theme = TestBed.inject(ThemeService);
    theme.toggle();
    TestBed.tick();

    expect(localStorage.getItem('nexora-theme')).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });

  it('allows theme changes in the current page when storage is unavailable', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('Storage unavailable');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('Storage unavailable');
    });
    const theme = TestBed.inject(ThemeService);
    expect(theme.theme()).toBe('light');

    theme.toggle();
    TestBed.tick();

    expect(theme.theme()).toBe('dark');
    expect(document.documentElement.dataset['theme']).toBe('dark');
  });
});
