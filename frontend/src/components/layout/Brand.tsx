import { Link } from 'react-router-dom';
import { cn } from '@/lib/utils';

/** CivicPulse wordmark: a pulse line inside a rounded tile plus the product name. */
export function Brand({ className, tone = 'dark' }: { className?: string; tone?: 'dark' | 'light' }) {
  return (
    <Link to="/" className={cn('group inline-flex items-center gap-2.5 outline-none', className)} aria-label="CivicPulse home">
      <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-primary text-primary-foreground shadow-sm transition-transform group-hover:scale-105">
        <svg viewBox="0 0 32 32" className="size-5" fill="none" aria-hidden="true">
          <path
            d="M3 17h5l2.5-7 4.5 13 3.5-10 2 4H29"
            stroke="currentColor"
            strokeWidth="2.4"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
      </span>
      <span className={cn('text-lg font-bold tracking-tight', tone === 'light' ? 'text-sidebar-foreground' : 'text-foreground')}>
        Civic<span className="text-primary">Pulse</span>
      </span>
    </Link>
  );
}
