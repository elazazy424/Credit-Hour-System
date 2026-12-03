import { shortTime, today } from './time';

describe('time helpers', () => {
  it('names the day the way the API does', () => {
    expect(today(new Date(2026, 11, 5))).toBe('Saturday');
    expect(today(new Date(2026, 11, 6))).toBe('Sunday');
  });

  it('drops the seconds', () => {
    expect(shortTime('09:30:00')).toBe('09:30');
  });
});
