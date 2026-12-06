import { limitsText, parseMark, partsOf } from './grades-panel';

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

describe('partsOf', () => {
  it('theory course: midterm 20, coursework 20, final 60', () => {
    const parts = partsOf({ midterm: 20, coursework: 20, practicalExam: null, final: 60 });
    expect(parts.map((p) => p.key)).toEqual(['midterm', 'coursework', 'final']);
    expect(parts.reduce((sum, p) => sum + p.max, 0)).toBe(100);
  });

  it('practical course adds the practical exam', () => {
    const parts = partsOf({ midterm: 20, coursework: 10, practicalExam: 10, final: 60 });
    expect(parts.map((p) => p.key)).toEqual(['midterm', 'coursework', 'practicalExam', 'final']);
    expect(limitsText(parts, (k) => k.replace('grades.', ''))).toBe('midterm 20 · coursework 10 · practicalExam 10 · final 60');
  });
});
