import { Link } from 'react-router-dom';
import { ArrowLeft, LayoutDashboard, MapPinOff } from 'lucide-react';
import { Button } from '@/components/ui/button';
import { useAuth } from '@/contexts/AuthContext';

/** Friendly fallback for unknown URLs or stale links. */
export function NotFoundPage() {
  const { status } = useAuth();

  return (
    <section className="mx-auto flex w-full max-w-xl flex-col items-center px-4 py-20 text-center sm:py-28">
      <span className="grid size-16 place-items-center rounded-2xl bg-primary/10 text-primary">
        <MapPinOff className="size-8" aria-hidden="true" />
      </span>
      <p className="mt-6 text-xs font-semibold tracking-[0.18em] text-muted-foreground uppercase">Error 404</p>
      <h1 className="mt-2 text-3xl font-bold tracking-tight text-foreground">We couldn&apos;t find that page</h1>
      <p className="mt-3 max-w-md text-sm leading-relaxed text-muted-foreground">
        The link may be out of date, or the page may have moved. Check the address, or use one of the shortcuts below.
      </p>
      <div className="mt-8 flex flex-wrap items-center justify-center gap-3">
        {status === 'authenticated' ? (
          <>
            <Button asChild>
              <Link to="/dashboard">
                <LayoutDashboard /> Go to my dashboard
              </Link>
            </Button>
            <Button asChild variant="outline">
              <Link to="/">
                <ArrowLeft /> Back to home
              </Link>
            </Button>
          </>
        ) : (
          <>
            <Button asChild>
              <Link to="/">
                <ArrowLeft /> Back to home
              </Link>
            </Button>
            <Button asChild variant="outline">
              <Link to="/login">Sign in</Link>
            </Button>
          </>
        )}
      </div>
    </section>
  );
}
