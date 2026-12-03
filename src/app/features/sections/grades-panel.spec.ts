import { parseMark } from './grades-panel';

describe('parseMark', () => {
  it('treats an empty box as not entered', () => {
    expect(parseMark('  ', 10)).toBeNull();
  });

  it('accepts marks within the part’s limit, decimals included', () => {
    expect(parseMark('7.5', 10)).toBe(7.5);
    expect(parseMark('60', 60)).toBe(60);
  });

  it('rejects marks outside the limit or not numbers', () => {
    expect(parseMark('11', 10)).toBe('invalid');
    expect(parseMark('-1', 10)).toBe('invalid');
    expect(parseMark('abc', 10)).toBe('invalid');
  });
});
