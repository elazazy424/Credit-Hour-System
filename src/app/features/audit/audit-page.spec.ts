import { parseChanges } from './audit-page';

describe('parseChanges', () => {
  it('reads old and new values of each field', () => {
    const changes = parseChanges(JSON.stringify({ Final: { Old: 38, New: 44 }, Code: { New: 'CSE101' }, Note: { Old: null } }));
    expect(changes).toEqual([
      { field: 'Final', old: '38', new: '44' },
      { field: 'Code', old: undefined, new: 'CSE101' },
      { field: 'Note', old: '∅', new: undefined },
    ]);
  });

  it('shows text that is not JSON as it is', () => {
    expect(parseChanges('not json')).toEqual([{ field: '—', new: 'not json' }]);
  });
});
