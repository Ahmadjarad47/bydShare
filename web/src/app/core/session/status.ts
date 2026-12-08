import { LinkState } from '../net/packet-socket';

export type StatusTone = 'info' | 'warn' | 'error' | 'ok';

export interface StatusView {
  /** One big, friendly line. */
  headline: string;
  /** Optional second line with the next thing the user can do. */
  detail: string;
  /** Show a spinner. */
  busy: boolean;
  tone: StatusTone;
  /** Offer the single "try again" action. */
  canRetry: boolean;
  /** Offer "اعرض هنا": take the phone over from another receiver / another window. */
  canTakeOver?: boolean;
}

export interface StatusInput {
  link: LinkState;
  /** Consecutive failed connection attempts. */
  failures: number;
  /** A Config packet has arrived: the phone is streaming. */
  configured: boolean;
  /** The browser can decode video at all. */
  supported: boolean;
  /** The phone refused us: it is mirroring to another screen. */
  busy?: boolean;
  /** Another tab of this browser owns the connection. */
  otherTab?: boolean;
}

/** Failures after which we stop saying "just wait" and start giving hints. */
export const HINT_AFTER_FAILURES = 3;
export const RETRY_AFTER_FAILURES = 2;

/** Turns connection state into short, friendly Arabic copy for the waiting screen. */
export function describeStatus(s: StatusInput): StatusView {
  if (!s.supported) {
    return {
      headline: 'هذا المتصفح لا يدعم عرض الفيديو',
      detail: 'جرّب متصفح Chrome حديثاً أو استخدم تطبيق الشاشة',
      busy: false,
      tone: 'error',
      canRetry: false,
    };
  }
  if (s.configured) return { headline: '', detail: '', busy: false, tone: 'ok', canRetry: false };
  if (s.otherTab) {
    return {
      headline: 'مفتوح في نافذة أخرى',
      detail: 'هذه النافذة لا تتصل حتى لا تتعارض مع الأخرى',
      busy: false,
      tone: 'info',
      canRetry: false,
      canTakeOver: true,
    };
  }
  if (s.busy) {
    return {
      headline: 'الجوال يعرض على شاشة أخرى',
      detail: 'يعيد المحاولة تلقائياً، أو اضغط لعرض الشاشة هنا',
      busy: false,
      tone: 'warn',
      canRetry: false,
      canTakeOver: true,
    };
  }

  const hint = s.failures >= HINT_AFTER_FAILURES;
  switch (s.link) {
    case 'open':
      return {
        headline: 'بانتظار موافقة الجوال — اضغط الإشعار على الجوال',
        detail: 'وافق على التقاط الشاشة لبدء البث',
        busy: true,
        tone: 'info',
        canRetry: false,
      };
    case 'waiting':
      return {
        headline: 'بانتظار الجوال…',
        detail: hint ? 'تأكد أن الهوتسبوت يعمل وأن BydShare مفتوح على الجوال' : 'سيتصل تلقائياً',
        busy: true,
        tone: hint ? 'warn' : 'info',
        canRetry: s.failures >= RETRY_AFTER_FAILURES,
      };
    case 'connecting':
      return {
        headline: 'جارٍ الاتصال بالجوال…',
        detail: hint ? 'تأكد أن الشاشة متصلة بهوتسبوت الجوال' : '',
        busy: true,
        tone: hint ? 'warn' : 'info',
        canRetry: false,
      };
    default:
      return { headline: 'جارٍ التحضير…', detail: '', busy: true, tone: 'info', canRetry: false };
  }
}
