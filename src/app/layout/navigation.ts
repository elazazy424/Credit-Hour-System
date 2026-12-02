export interface NavItem {
  /** Translation key under "nav." */
  key: string;
  icon: string;
  path: string;
  /** Pages that exist; the others show a "coming next" page for now. */
  ready?: boolean;
  adminOnly?: boolean;
}

export interface NavGroup {
  key: string;
  items: NavItem[];
}

export const NAVIGATION: NavGroup[] = [
  { key: 'overview', items: [{ key: 'dashboard', icon: 'inbox', path: '/', ready: true }] },
  {
    key: 'catalog',
    items: [
      { key: 'faculties', icon: 'account_balance', path: '/faculties' },
      { key: 'departments', icon: 'apartment', path: '/departments' },
      { key: 'programs', icon: 'menu_book', path: '/programs' },
      { key: 'courses', icon: 'library_books', path: '/courses', ready: true },
    ],
  },
  {
    key: 'scheduling',
    items: [
      { key: 'semesters', icon: 'date_range', path: '/semesters' },
      { key: 'rooms', icon: 'meeting_room', path: '/rooms' },
      { key: 'sections', icon: 'view_list', path: '/sections' },
      { key: 'timetable', icon: 'calendar_view_week', path: '/timetable' },
    ],
  },
  {
    key: 'people',
    items: [
      { key: 'students', icon: 'groups', path: '/students', ready: true },
      { key: 'instructors', icon: 'co_present', path: '/instructors' },
    ],
  },
  { key: 'academics', items: [{ key: 'grades', icon: 'grading', path: '/grades' }] },
  {
    key: 'system',
    items: [
      { key: 'users', icon: 'manage_accounts', path: '/users', adminOnly: true },
      { key: 'audit', icon: 'history', path: '/audit' },
    ],
  },
];

export const ALL_NAV_ITEMS: NavItem[] = NAVIGATION.flatMap((group) => group.items);
