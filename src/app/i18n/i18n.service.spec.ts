import { TestBed } from '@angular/core/testing';
import { I18nService } from './i18n.service';

describe('I18nService', () => {
  let i18n: I18nService;

  beforeEach(() => {
    localStorage.clear();
    i18n = TestBed.inject(I18nService);
  });

  it('translates and fills placeholders', () => {
    expect(i18n.t('courses.created', { code: 'CSE371' })).toBe('Course CSE371 created');
    i18n.setLanguage('ar');
    expect(i18n.t('courses.created', { code: 'CSE371' })).toBe('تم إنشاء المقرر CSE371');
  });

  it('switches the page to right-to-left for Arabic and remembers the choice', () => {
    i18n.setLanguage('ar');
    TestBed.tick();
    expect(document.documentElement.dir).toBe('rtl');
    expect(document.documentElement.lang).toBe('ar');
    expect(localStorage.getItem('chs.admin.language')).toBe('ar');
  });

  it('returns the key for unknown texts', () => {
    expect(i18n.t('no.such.key')).toBe('no.such.key');
  });
});
