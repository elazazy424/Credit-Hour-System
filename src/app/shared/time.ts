import { DayOfWeek, Meeting, WEEK_DAYS } from '../core/models';
import { I18nService } from '../i18n/i18n.service';

/** "09:00:00" → "09:00". */
export function shortTime(value: string): string {
  return value.slice(0, 5);
}

/** "09:00" (from a time input) → "09:00:00" for the API. */
export function toApiTime(value: string): string {
  return value.length === 5 ? `${value}:00` : value;
}

/** Minutes since midnight, for placing meetings on the timetable. */
export function minutes(value: string): number {
  const [h, m] = value.split(':').map(Number);
  return h * 60 + m;
}

export function dayOrder(day: DayOfWeek): number {
  return WEEK_DAYS.indexOf(day);
}

/** e.g. "Sun 09:00–10:30 · B-204", one line per meeting, in week order. */
export function meetingSummary(meetings: Meeting[], i18n: I18nService): string[] {
  return [...meetings]
    .sort((a, b) => dayOrder(a.day) - dayOrder(b.day) || a.startTime.localeCompare(b.startTime))
    .map((m) => `${i18n.t('dayShort.' + m.day)} ${shortTime(m.startTime)}–${shortTime(m.endTime)} · ${m.roomName}`);
}

const JS_DAYS: DayOfWeek[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

/** Today's day of the week, as the API names it. */
export function today(now = new Date()): DayOfWeek {
  return JS_DAYS[now.getDay()];
}
