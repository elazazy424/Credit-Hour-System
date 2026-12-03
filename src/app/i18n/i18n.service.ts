import { Directionality } from '@angular/cdk/bidi';
import { DOCUMENT } from '@angular/common';
import { Injectable, Pipe, PipeTransform, computed, effect, inject, signal } from '@angular/core';
import { AR } from './ar';
import { EN, Dictionary } from './en';

export type Language = 'en' | 'ar';
const STORAGE_KEY = 'chs.instructor.language';
const DICTIONARIES: Record<Language, Dictionary> = { en: EN, ar: AR };

/**
 * Runtime English/Arabic switching. Angular's built-in i18n needs one build per language, so a small
 * dictionary service is used instead; Arabic also flips the page to right-to-left.
 */
@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly document = inject(DOCUMENT);

  readonly language = signal<Language>(readStored());
  readonly dir = computed(() => (this.language() === 'ar' ? 'rtl' : 'ltr'));
  /** Locale for numbers and dates; Arabic keeps Latin digits, which suit student numbers and codes. */
  readonly locale = computed(() => (this.language() === 'ar' ? 'ar-EG-u-nu-latn' : 'en-GB'));

  constructor() {
    const directionality = inject(Directionality);
    effect(() => {
      const dir = this.dir();
      const html = this.document.documentElement;
      html.lang = this.language();
      html.dir = dir;
      // Material reads the direction from this service; it only looks at the page once, at startup.
      if (directionality.valueSignal() !== dir) {
        directionality.valueSignal.set(dir);
        directionality.change.emit(dir);
      }
    });
  }

  setLanguage(language: Language): void {
    this.language.set(language);
    localStorage.setItem(STORAGE_KEY, language);
  }

  toggle(): void {
    this.setLanguage(this.language() === 'ar' ? 'en' : 'ar');
  }

  /** A date ("2026-12-02" or an ISO timestamp) in the current language, e.g. 2 Dec 2026. */
  date(value: string | null | undefined): string {
    if (!value) return '';
    const date = new Date(value.length === 10 ? `${value}T00:00:00` : value);
    return new Intl.DateTimeFormat(this.locale(), { day: 'numeric', month: 'short', year: 'numeric' }).format(date);
  }

  /** A number with a fixed count of decimals, e.g. a GPA. */
  number(value: number, decimals = 2): string {
    return new Intl.NumberFormat(this.locale(), { minimumFractionDigits: decimals, maximumFractionDigits: decimals }).format(value);
  }

  /** Looks up a key such as "nav.courses"; {name} placeholders are filled from params. Falls back to English. */
  t(key: string, params?: Record<string, string | number>): string {
    const text = lookup(DICTIONARIES[this.language()], key) ?? lookup(EN, key) ?? key;
    return params ? text.replace(/\{(\w+)\}/g, (_, name: string) => String(params[name] ?? `{${name}}`)) : text;
  }
}

/** {{ 'nav.courses' | t }} — impure so the text changes as soon as the language does. */
@Pipe({ name: 't', pure: false })
export class TranslatePipe implements PipeTransform {
  private readonly i18n = inject(I18nService);

  transform(key: string, params?: Record<string, string | number>): string {
    return this.i18n.t(key, params);
  }
}

function lookup(dictionary: Dictionary, key: string): string | undefined {
  let node: unknown = dictionary;
  for (const part of key.split('.')) {
    if (node === null || typeof node !== 'object') return undefined;
    node = (node as Record<string, unknown>)[part];
  }
  return typeof node === 'string' ? node : undefined;
}

function readStored(): Language {
  return localStorage.getItem(STORAGE_KEY) === 'ar' ? 'ar' : 'en';
}
