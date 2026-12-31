import { Link, Outlet, useLocation } from 'react-router-dom';
import { Brand } from '@/components/layout/Brand';
import { Button } from '@/components/ui/button';
import { useAuth } from '@/contexts/AuthContext';

export function PublicLayout() {
  const { status } = useAuth();
  const { pathname } = useLocation();
  const onAuthPage = ['/login', '/register', '/forgot-password', '/reset-password'].some((path) => pathname.startsWith(path));

  return (
    <div className="flex min-h-dvh flex-col bg-background">
      <header className="sticky top-0 z-40 border-b border-border/70 bg-background/85 backdrop-blur">
        <div className="mx-auto flex h-16 w-full max-w-6xl items-center justify-between gap-4 px-4 sm:px-6">
          <Brand />
          <nav className="hidden items-center gap-1 text-sm font-medium text-muted-foreground md:flex" aria-label="Main">
            <a href="/#how-it-works" className="rounded-lg px-3 py-2 transition-colors hover:bg-muted hover:text-foreground">
              How it works
            </a>
            <a href="/#features" className="rounded-lg px-3 py-2 transition-colors hover:bg-muted hover:text-foreground">
              Features
            </a>
            <a href="/#for-teams" className="rounded-lg px-3 py-2 transition-colors hover:bg-muted hover:text-foreground">
              For city teams
            </a>
            <Link
              to="/about"
              className={
                pathname.startsWith('/about')
                  ? 'rounded-lg bg-muted px-3 py-2 font-semibold text-foreground'
                  : 'rounded-lg px-3 py-2 transition-colors hover:bg-muted hover:text-foreground'
              }
            >
              About
            </Link>
          </nav>
          <div className="flex items-center gap-2">
            {status === 'authenticated' ? (
              <Button asChild size="sm">
                <Link to="/dashboard">Open dashboard</Link>
              </Button>
            ) : onAuthPage ? (
              <>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/">Home</Link>
                </Button>
                <Button asChild variant="outline" size="sm">
                  <Link to={pathname.startsWith('/login') ? '/register' : '/login'}>
                    {pathname.startsWith('/login') ? 'Create account' : 'Sign in'}
                  </Link>
                </Button>
              </>
            ) : (
              <>
                <Button asChild variant="ghost" size="sm">
                  <Link to="/login">Sign in</Link>
                </Button>
                <Button asChild size="sm">
                  <Link to="/register">Create account</Link>
                </Button>
              </>
            )}
          </div>
        </div>
      </header>

      <main className="flex-1">
        <Outlet />
      </main>

      <footer className="border-t bg-card">
        <div className="mx-auto flex w-full max-w-6xl flex-col items-start justify-between gap-4 px-4 py-8 text-sm text-muted-foreground sm:flex-row sm:items-center sm:px-6">
          <div className="flex items-center gap-3">
            <Brand />
          </div>
          <p className="max-w-md text-xs leading-relaxed">
            CivicPulse connects residents with the departments that keep their neighbourhoods running — transparently, from
            report to resolution.
          </p>
          <div className="flex items-center gap-4 text-xs">
            <Link to="/about" className="hover:text-foreground">
              About
            </Link>
            <Link to="/login" className="hover:text-foreground">
              Sign in
            </Link>
            <Link to="/register" className="hover:text-foreground">
              Create account
            </Link>
          </div>
        </div>
      </footer>
    </div>
  );
}
