import { Link } from 'react-router-dom';
import {
  ArrowRight,
  BellRing,
  Building2,
  CheckCircle2,
  ClipboardCheck,
  Globe2,
  HeartHandshake,
  Layers,
  LockKeyhole,
  MapPin,
  Search,
  ShieldCheck,
  Sparkles,
  Users,
} from 'lucide-react';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardHeader, CardTitle } from '@/components/ui/card';

const principles = [
  {
    icon: HeartHandshake,
    title: 'Residents first',
    text: 'Reporting a problem should take a minute, not a phone queue. Every status change is explained in plain language so people always know where their issue stands.',
  },
  {
    icon: ShieldCheck,
    title: 'Accountable by default',
    text: 'Each action — triage, assignment, status change, resolution — is attributable, timestamped and recorded in an append-only history that residents and auditors can review.',
  },
  {
    icon: LockKeyhole,
    title: 'Private where it matters',
    text: 'Reporter identities and exact home coordinates are never shown on the public map. Nearby coordinates are rounded, rejected reports are hidden, and internal notes stay internal.',
  },
  {
    icon: Globe2,
    title: 'Built to travel',
    text: 'CivicPulse starts in Sri Lanka and is designed for any municipality. Geography rules, categories, departments and tolerances are configuration — not hardcoded assumptions.',
  },
];

const journey = [
  { icon: MapPin, title: 'Report', text: 'A resident pins the location, describes the problem, chooses a category and priority, and attaches photos.' },
  { icon: Search, title: 'Check', text: 'Possible duplicate reports nearby are suggested immediately. Nothing is merged automatically — people stay in control.' },
  { icon: ClipboardCheck, title: 'Triage', text: 'Department managers review the report, approve or reject it with reasons, and route it to the right team.' },
  { icon: Users, title: 'Assign', text: 'Managers assign the issue to a staff member, with workload visible so the right person gets the work.' },
  { icon: Layers, title: 'Resolve', text: 'Staff update progress, add evidence of the fix and keep residents informed through comments and live notifications.' },
  { icon: CheckCircle2, title: 'Confirm', text: 'The resident confirms the resolution or reopens the issue if the fix is inadequate — closing the loop transparently.' },
];

const roles = [
  {
    icon: Users,
    title: 'Citizens',
    points: ['Report issues with photos and an exact map pin', 'Follow status history and comment on their reports', 'Confirm a fix or reopen an inadequate resolution'],
  },
  {
    icon: ClipboardCheck,
    title: 'Staff',
    points: ['See only issues assigned to them or their department', 'Update status, progress and resolution evidence', 'Add internal notes that citizens can never see'],
  },
  {
    icon: Building2,
    title: 'Department managers',
    points: ['Triage department issues and assign or reassign work', 'Monitor staff workload and turnaround performance', 'Use live department analytics to spot demand patterns'],
  },
  {
    icon: ShieldCheck,
    title: 'Administrators',
    points: ['Manage users, roles, departments and categories', 'Tune duplicate-detection and reporting rules at runtime', 'Review system-wide analytics and audit logs'],
  },
];

const stack = [
  'ASP.NET Core 10 Web API',
  'Entity Framework Core + PostgreSQL',
  'ASP.NET Core Identity + JWT with rotating refresh tokens',
  'SignalR real-time notifications',
  'FluentValidation + Serilog + OpenAPI',
  'React + TypeScript + Vite + Tailwind CSS',
  'Leaflet + OpenStreetMap',
  'Docker, Docker Compose and GitHub Actions',
];

export function AboutPage() {
  return (
    <div>
      {/* Hero */}
      <section className="relative overflow-hidden border-b bg-sidebar text-sidebar-foreground">
        <div className="bg-grid absolute inset-0 opacity-60" aria-hidden="true" />
        <div className="relative mx-auto w-full max-w-6xl px-4 py-20 sm:px-6 sm:py-24">
          <div className="max-w-3xl">
            <span className="inline-flex items-center gap-2 rounded-full border border-white/15 bg-white/5 px-3 py-1 text-xs font-medium text-sidebar-muted">
              <Sparkles className="size-3.5 text-amber-300" /> About CivicPulse
            </span>
            <h1 className="mt-5 text-4xl font-bold leading-tight tracking-tight text-white sm:text-5xl">
              Your Community. Your Voice. Real Change.
            </h1>
            <p className="mt-5 max-w-2xl text-base leading-relaxed text-sidebar-muted sm:text-lg">
              CivicPulse is a smart community issue tracker that connects residents with the municipal teams responsible
              for fixing local problems — and makes every step of that journey visible to everyone involved.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <Button asChild size="lg">
                <Link to="/register">
                  Report an issue <ArrowRight />
                </Link>
              </Button>
              <Button asChild size="lg" variant="outline" className="border-white/20 bg-transparent text-white hover:bg-white/10 hover:text-white">
                <Link to="/login">Sign in to your account</Link>
              </Button>
            </div>
          </div>
        </div>
      </section>

      {/* Mission */}
      <section className="mx-auto grid w-full max-w-6xl gap-10 px-4 py-16 sm:px-6 lg:grid-cols-[1fr_1.1fr] lg:py-20">
        <div>
          <p className="text-xs font-semibold tracking-[0.18em] text-primary uppercase">Why we built it</p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-foreground">A pothole is small. Being ignored is not.</h2>
          <div className="mt-5 space-y-4 text-sm leading-relaxed text-muted-foreground sm:text-base">
            <p>
              Across Sri Lanka and around the world, citizens report the same broken streetlight, blocked drain or
              overflowing bin to several offices — often by phone, with no reference number and no way to follow up.
              Municipal teams, meanwhile, field the same reports repeatedly without a shared picture of demand.
            </p>
            <p>
              CivicPulse replaces that fragmented loop with one transparent workflow. Residents report once with
              location and photo evidence. Departments triage, assign and resolve with clear ownership. Everyone sees
              the same timeline.
            </p>
            <p>
              The result is less duplicated effort for councils, faster turnaround for communities and a public record
              of promises kept.
            </p>
          </div>
        </div>

        <div className="grid gap-4 sm:grid-cols-2">
          {principles.map((principle) => {
            const Icon = principle.icon;
            return (
              <Card key={principle.title} className="h-full">
                <CardHeader>
                  <span className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                    <Icon className="size-5" aria-hidden="true" />
                  </span>
                  <CardTitle className="mt-2">{principle.title}</CardTitle>
                </CardHeader>
                <CardContent>
                  <p className="text-sm leading-relaxed text-muted-foreground">{principle.text}</p>
                </CardContent>
              </Card>
            );
          })}
        </div>
      </section>

      {/* How an issue travels */}
      <section className="border-y bg-card/60">
        <div className="mx-auto w-full max-w-6xl px-4 py-16 sm:px-6 lg:py-20">
          <div className="max-w-2xl">
            <p className="text-xs font-semibold tracking-[0.18em] text-primary uppercase">From report to result</p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-foreground">One issue, six accountable steps</h2>
            <p className="mt-4 text-sm leading-relaxed text-muted-foreground sm:text-base">
              Every step below is enforced by the backend workflow. Invalid status jumps are rejected, and each
              transition is written to the issue&apos;s permanent history with who made it, when and why.
            </p>
          </div>

          <ol className="mt-10 grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
            {journey.map((step, index) => {
              const Icon = step.icon;
              return (
                <li key={step.title} className="rounded-xl border bg-card p-5 shadow-card">
                  <div className="flex items-center gap-3">
                    <span className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                      <Icon className="size-5" aria-hidden="true" />
                    </span>
                    <span className="text-xs font-semibold tracking-[0.14em] text-muted-foreground uppercase">
                      Step {index + 1}
                    </span>
                  </div>
                  <h3 className="mt-4 text-base font-semibold text-foreground">{step.title}</h3>
                  <p className="mt-1.5 text-sm leading-relaxed text-muted-foreground">{step.text}</p>
                </li>
              );
            })}
          </ol>
        </div>
      </section>

      {/* Roles */}
      <section className="mx-auto w-full max-w-6xl px-4 py-16 sm:px-6 lg:py-20">
        <div className="max-w-2xl">
          <p className="text-xs font-semibold tracking-[0.18em] text-primary uppercase">Four roles, one platform</p>
          <h2 className="mt-3 text-3xl font-bold tracking-tight text-foreground">Designed for everyone in the loop</h2>
          <p className="mt-4 text-sm leading-relaxed text-muted-foreground sm:text-base">
            Permissions are enforced on the server for every request — not just hidden in the interface.
          </p>
        </div>

        <div className="mt-10 grid gap-4 md:grid-cols-2">
          {roles.map((role) => {
            const Icon = role.icon;
            return (
              <Card key={role.title}>
                <CardHeader>
                  <div className="flex items-center gap-3">
                    <span className="grid size-10 place-items-center rounded-xl bg-accent text-accent-foreground">
                      <Icon className="size-5" aria-hidden="true" />
                    </span>
                    <CardTitle>{role.title}</CardTitle>
                  </div>
                </CardHeader>
                <CardContent>
                  <ul className="space-y-2.5">
                    {role.points.map((point) => (
                      <li key={point} className="flex items-start gap-2.5 text-sm leading-relaxed text-muted-foreground">
                        <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-success" aria-hidden="true" />
                        <span>{point}</span>
                      </li>
                    ))}
                  </ul>
                </CardContent>
              </Card>
            );
          })}
        </div>
      </section>

      {/* Technology + realtime */}
      <section className="border-t bg-card/60">
        <div className="mx-auto grid w-full max-w-6xl gap-10 px-4 py-16 sm:px-6 lg:grid-cols-2 lg:py-20">
          <div>
            <p className="text-xs font-semibold tracking-[0.18em] text-primary uppercase">Under the hood</p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight text-foreground">Modern, maintainable engineering</h2>
            <p className="mt-4 text-sm leading-relaxed text-muted-foreground sm:text-base">
              CivicPulse is built as a modular monolith with Clean Architecture: a domain core with no infrastructure
              dependencies, CQRS-style use cases in the application layer, EF Core persistence in infrastructure and a
              thin REST + SignalR API surface.
            </p>
            <ul className="mt-6 grid gap-2.5 sm:grid-cols-2">
              {stack.map((item) => (
                <li key={item} className="flex items-start gap-2 text-sm text-muted-foreground">
                  <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden="true" />
                  <span>{item}</span>
                </li>
              ))}
            </ul>
          </div>

          <Card className="self-start">
            <CardHeader>
              <div className="flex items-center gap-3">
                <span className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                  <BellRing className="size-5" aria-hidden="true" />
                </span>
                <CardTitle>What residents and teams get notified about</CardTitle>
              </div>
            </CardHeader>
            <CardContent>
              <ul className="space-y-3 text-sm leading-relaxed text-muted-foreground">
                <li>Real-time status changes pushed over encrypted SignalR connections to the people involved.</li>
                <li>Assignment and reassignment alerts for staff and the reporting resident.</li>
                <li>New public comments from staff, and resolution updates with evidence.</li>
                <li>Reopened-issue alerts back to the assigned team so nothing falls through the cracks.</li>
              </ul>
              <p className="mt-5 rounded-lg border bg-muted/40 px-3.5 py-2.5 text-xs leading-relaxed text-muted-foreground">
                Connections are authenticated and each message is addressed to a specific user — people only ever
                receive notifications intended for them.
              </p>
            </CardContent>
          </Card>
        </div>
      </section>

      {/* CTA */}
      <section className="mx-auto w-full max-w-6xl px-4 py-16 sm:px-6">
        <div className="relative overflow-hidden rounded-2xl bg-sidebar px-6 py-12 text-center text-sidebar-foreground sm:px-12">
          <div className="bg-grid absolute inset-0 opacity-50" aria-hidden="true" />
          <div className="relative mx-auto max-w-2xl">
            <h2 className="text-2xl font-bold tracking-tight text-white sm:text-3xl">See something that needs fixing?</h2>
            <p className="mt-3 text-sm leading-relaxed text-sidebar-muted sm:text-base">
              Create a free account, drop a pin on the map and tell your council what is happening. Then watch it get
              fixed — one honest status update at a time.
            </p>
            <div className="mt-7 flex flex-wrap justify-center gap-3">
              <Button asChild size="lg">
                <Link to="/register">
                  Create a citizen account <ArrowRight />
                </Link>
              </Button>
              <Button asChild size="lg" variant="outline" className="border-white/20 bg-transparent text-white hover:bg-white/10 hover:text-white">
                <Link to="/">Explore the home page</Link>
              </Button>
            </div>
          </div>
        </div>
      </section>
    </div>
  );
}
