import { Check, X } from 'lucide-react';
import { cn } from '@/lib/utils';

const rules: { label: string; test: (value: string) => boolean }[] = [
  { label: 'At least 8 characters', test: (value) => value.length >= 8 },
  { label: 'One uppercase letter', test: (value) => /[A-Z]/.test(value) },
  { label: 'One lowercase letter', test: (value) => /[a-z]/.test(value) },
  { label: 'One number', test: (value) => /\d/.test(value) },
  { label: 'One special character', test: (value) => /[^A-Za-z0-9]/.test(value) },
];

/** Mirrors the server-side password policy so users get immediate, specific feedback. */
export function PasswordChecklist({ password, className }: { password: string; className?: string }) {
  return (
    <ul className={cn('grid grid-cols-1 gap-x-4 gap-y-1.5 text-xs sm:grid-cols-2', className)} aria-label="Password requirements">
      {rules.map((rule) => {
        const passed = rule.test(password);
        return (
          <li key={rule.label} className={cn('inline-flex items-center gap-1.5 transition-colors', passed ? 'text-emerald-700' : 'text-muted-foreground')}>
            <span className={cn('grid size-4 place-items-center rounded-full', passed ? 'bg-emerald-100 text-emerald-700' : 'bg-muted text-muted-foreground')}>
              {passed ? <Check className="size-3" /> : <X className="size-3" />}
            </span>
            {rule.label}
          </li>
        );
      })}
    </ul>
  );
}

export function isStrongPassword(value: string): boolean {
  return rules.every((rule) => rule.test(value)) && value.length <= 128;
}
