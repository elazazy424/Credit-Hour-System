import { of } from 'rxjs';
import { allPages } from './api.service';
import { PagedResult } from './models';

const page = (n: number, items: number[], total: number): PagedResult<number> => ({
  items, page: n, pageSize: 2, totalCount: total, totalPages: Math.ceil(total / 2), hasNextPage: n * 2 < total,
});

describe('allPages', () => {
  it('loads every page and joins them in order', () => {
    const requested: number[] = [];
    let result: number[] = [];
    allPages((n) => {
      requested.push(n);
      return of(page(n, [n * 10, n * 10 + 1].slice(0, n === 3 ? 1 : 2), 5));
    }).subscribe((r) => (result = r));
    expect(requested).toEqual([1, 2, 3]);
    expect(result).toEqual([10, 11, 20, 21, 30]);
  });

  it('makes one request when everything fits on the first page', () => {
    let calls = 0;
    allPages((n) => {
      calls++;
      return of(page(n, [1], 1));
    }).subscribe();
    expect(calls).toBe(1);
  });
});
