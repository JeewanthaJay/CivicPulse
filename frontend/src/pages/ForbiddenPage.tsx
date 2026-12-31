import { Link } from 'react-router-dom';
import { ArrowLeft, LayoutDashboard, ShieldX } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { useAuth } from '@/contexts/AuthContext';

/** Shown when a signed-in user opens a route that is restricted to a different role. */
export function ForbiddenPage() {
  const { status } = useAuth();

  return (
    <section className="mx-auto flex w-full max-w-xl flex-col items-center px-4 py-20 text-center sm:py-28">
      <span className="grid size-16 place-items-center rounded-2xl bg-amber-100 text-amber-700">
        <ShieldX className="size-8" aria-hidden="true" />
      </span>
      <p className="mt-6 text-xs font-semibold tracking-[0.18em] text-muted-foreground uppercase">Error 403</p>
      <h1 className="mt-2 text-3xl font-bold tracking-tight text-foreground">You don&apos;t have access to this page</h1>
      <p className="mt-3 max-w-md text-sm leading-relaxed text-muted-foreground">
        This area is limited to a different role. Your account permissions are enforced on the server, so nothing here
        was changed or exposed. Head back to your dashboard to continue where you left off.
      </p>
      <div className="mt-8 flex flex-wrap items-center justify-center gap-3">
        {status === 'authenticated' ? (
          <Button asChild>
            <Link to="/dashboard">
              <LayoutDashboard /> Go to my dashboard
            </Link>
          </Button>
        ) : (
          <Button asChild>
            <Link to="/login">Sign in</Link>
          </Button>
        )}
        <Button asChild variant="outline">
          <Link to="/">
            <ArrowLeft /> Back to home
          </Link>
        </Button>
      </div>
    </section>
  );
}
