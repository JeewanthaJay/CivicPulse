import { Link } from 'react-router-dom';
import {
  ArrowRight,
  BarChart3,
  BellRing,
  Check,
  CheckCircle2,
  ClipboardCheck,
  Clock,
  ImagePlus,
  Layers,
  MapPin,
  Search,
  ShieldCheck,
  Users,
} from 'lucide-react';
import { Button } from '@/components/ui/button';

const steps = [
  {
    icon: MapPin,
    title: 'Report it in seconds',
    text: 'Pin the exact spot on the map, add a description, pick a priority and attach photos of the problem.',
  },
  {
    icon: Search,
    title: 'Duplicate check built in',
    text: 'Before you submit, CivicPulse suggests similar nearby reports so the same problem is not worked on twice.',
  },
  {
    icon: ClipboardCheck,
    title: 'Triaged and assigned',
    text: 'Department managers review each report, reject what is out of scope, approve what is valid and assign the right crew.',
  },
  {
    icon: CheckCircle2,
    title: 'Follow it to resolution',
    text: 'Track every status change in real time. When the work is done, confirm the fix or reopen the issue if it is not right.',
  },
];

const features = [
  {
    icon: ImagePlus,
    title: 'Evidence that speaks',
    text: 'Photos make reports clearer. Every upload is validated for type, size and real image content before it is stored.',
  },
  {
    icon: Layers,
    title: 'One transparent workflow',
    text: 'Submitted → Under review → Approved → Assigned → In progress → Resolved. Every step is timestamped and explained.',
  },
  {
    icon: BellRing,
    title: 'Live notifications',
    text: 'Residents and crews get notified instantly when an issue is assigned, commented on, resolved or reopened.',
  },
  {
    icon: MapPin,
    title: 'Community map',
    text: 'See what is happening around you. Nearby coordinates are rounded and rejected reports are left off the public view.',
  },
  {
    icon: BarChart3,
    title: 'Analytics from real data',
    text: 'Department managers and administrators see live workloads, resolution times, category trends and status breakdowns.',
  },
  {
    icon: ShieldCheck,
    title: 'Secure by design',
    text: 'Role-based access on every endpoint, short-lived access tokens with rotating refresh cookies, rate limiting and audit logs.',
  },
];

const roles = [
  {
    icon: Users,
    title: 'Citizens',
    points: ['Report local problems with photos', 'Track each report from start to finish', 'Comment and confirm or reopen fixes'],
  },
  {
    icon: ClipboardCheck,
    title: 'Field staff',
    points: ['See only what is assigned to you', 'Start work and mark issues resolved', 'Keep a clear record with notes and evidence'],
  },
  {
    icon: BarChart3,
    title: 'Department managers',
    points: ['Review and approve incoming reports', 'Balance workloads across staff', 'Watch category trends and resolution times'],
  },
  {
    icon: ShieldCheck,
    title: 'Administrators',
    points: ['Manage users, departments and categories', 'Tune duplicate detection and upload limits', 'Review a complete audit trail of actions'],
  },
];

/** Illustrative product preview shown in the hero (not connected to live data). */
function ProductPreview() {
  return (
    <div className="relative" aria-label="Illustrative preview of an issue being tracked">
      <div className="absolute -inset-4 -z-0 rounded-[2rem] bg-primary/25 blur-2xl" aria-hidden="true" />
      <div className="relative rounded-2xl border border-white/10 bg-white/[0.07] p-4 shadow-elevated backdrop-blur">
        <div className="rounded-xl bg-card p-5 text-foreground shadow-card">
          <div className="flex items-center justify-between gap-3">
            <span className="font-mono text-xs font-semibold text-primary">CP-2026-000128</span>
            <span className="inline-flex items-center gap-1.5 rounded-full border border-blue-200 bg-blue-50 px-2.5 py-0.5 text-xs font-medium text-blue-800">
              <span className="size-1.5 rounded-full bg-blue-500" /> In progress
            </span>
          </div>
          <h3 className="mt-2 text-base font-semibold leading-snug">Deep pothole on Galle Road</h3>
          <p className="mt-1 text-xs leading-relaxed text-muted-foreground">
            Large pothole in front of the market entrance — vehicles are swerving into the opposite lane.
          </p>

          <ol className="mt-5 space-y-0">
            {[
              { label: 'Reported', detail: 'Photo and exact location attached', state: 'done' },
              { label: 'Approved', detail: 'Reviewed by the roads department', state: 'done' },
              { label: 'Assigned to a crew', detail: 'Road Maintenance · Nimal P.', state: 'done' },
              { label: 'Work in progress', detail: 'Crew scheduled for this morning', state: 'current' },
              { label: 'Resolved & confirmed', detail: 'Waiting for the reporter', state: 'todo' },
            ].map((step, index, list) => (
              <li key={step.label} className="relative flex gap-3 pb-4 last:pb-0">
                {index < list.length - 1 ? (
                  <span className="absolute top-5 left-[9px] h-full w-px bg-border" aria-hidden="true" />
                ) : null}
                <span
                  className={
                    step.state === 'done'
                      ? 'relative z-10 mt-0.5 grid size-[19px] shrink-0 place-items-center rounded-full bg-emerald-500 text-white'
                      : step.state === 'current'
                        ? 'relative z-10 mt-0.5 grid size-[19px] shrink-0 place-items-center rounded-full border-2 border-primary bg-card'
                        : 'relative z-10 mt-0.5 grid size-[19px] shrink-0 place-items-center rounded-full border-2 border-border bg-card'
                  }
                >
                  {step.state === 'done' ? <Check className="size-3" /> : null}
                  {step.state === 'current' ? <span className="size-2 rounded-full bg-primary" /> : null}
                </span>
                <div className="min-w-0">
                  <p className={step.state === 'todo' ? 'text-sm font-medium text-muted-foreground' : 'text-sm font-medium'}>{step.label}</p>
                  <p className="text-xs text-muted-foreground">{step.detail}</p>
                </div>
              </li>
            ))}
          </ol>
        </div>

        <div className="mt-3 flex items-center gap-3 rounded-xl bg-white/10 px-4 py-3 text-white">
          <span className="grid size-9 shrink-0 place-items-center rounded-full bg-amber-300 text-slate-950">
            <BellRing className="size-4" />
          </span>
          <div className="min-w-0">
            <p className="text-sm font-medium">Live status updates</p>
            <p className="truncate text-xs text-sidebar-muted">Residents hear about every change the moment it happens.</p>
          </div>
        </div>
      </div>
    </div>
  );
}

export function LandingPage() {
  return (
    <div>
      {/* Hero ------------------------------------------------------------- */}
      <section className="relative overflow-hidden bg-sidebar text-sidebar-foreground">
        <div className="absolute inset-0 bg-grid opacity-60" aria-hidden="true" />
        <div className="absolute -top-40 -right-24 size-[460px] rounded-full bg-primary/35 blur-3xl" aria-hidden="true" />
        <div className="absolute -bottom-48 -left-24 size-[380px] rounded-full bg-teal-500/20 blur-3xl" aria-hidden="true" />

        <div className="relative mx-auto grid w-full max-w-6xl gap-14 px-4 py-20 sm:px-6 lg:grid-cols-[1.05fr_0.95fr] lg:items-center lg:py-28">
          <div>
            <span className="inline-flex items-center gap-2 rounded-full border border-white/15 bg-white/5 px-3 py-1 text-xs font-medium text-sidebar-foreground/90">
              <span className="size-1.5 rounded-full bg-amber-300" /> Community issue tracking, end to end
            </span>
            <h1 className="mt-6 text-4xl leading-[1.08] font-bold tracking-tight sm:text-5xl lg:text-[56px]">
              See it. Report it.
              <br />
              <span className="text-amber-300">Get it fixed.</span>
            </h1>
            <p className="mt-6 max-w-xl text-base leading-relaxed text-sidebar-muted sm:text-lg">
              CivicPulse gives residents a direct line to the teams that maintain their neighbourhood — and gives those
              teams the tools to triage, assign and resolve every report in the open.
            </p>
            <div className="mt-8 flex flex-wrap gap-3">
              <Button asChild size="lg" className="bg-white text-sidebar shadow-lg hover:bg-white/90">
                <Link to="/register">
                  Create your account <ArrowRight />
                </Link>
              </Button>
              <Button
                asChild
                size="lg"
                variant="outline"
                className="border-white/25 bg-transparent text-white hover:bg-white/10 hover:text-white"
              >
                <Link to="/login">Sign in</Link>
              </Button>
            </div>
            <ul className="mt-9 flex flex-wrap gap-x-6 gap-y-2 text-sm text-sidebar-muted">
              {['Free for residents', 'Photo evidence', 'Real-time progress'].map((item) => (
                <li key={item} className="inline-flex items-center gap-2">
                  <span className="grid size-4 place-items-center rounded-full bg-emerald-400/20 text-emerald-300">
                    <Check className="size-3" />
                  </span>
                  {item}
                </li>
              ))}
            </ul>
          </div>

          <ProductPreview />
        </div>
      </section>

      {/* How it works ----------------------------------------------------- */}
      <section id="how-it-works" className="scroll-mt-20 py-20">
        <div className="mx-auto w-full max-w-6xl px-4 sm:px-6">
          <div className="mx-auto max-w-2xl text-center">
            <p className="text-xs font-semibold tracking-[0.16em] text-primary uppercase">How it works</p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight sm:text-4xl">From a photo on the street to a fix you can see</h2>
            <p className="mt-4 text-base leading-relaxed text-muted-foreground">
              Every report follows the same clear path, so residents always know what is happening and teams always know
              what comes next.
            </p>
          </div>

          <ol className="mt-12 grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {steps.map((step, index) => {
              const Icon = step.icon;
              return (
                <li key={step.title} className="relative rounded-xl border bg-card p-5 shadow-card">
                  <div className="flex items-center justify-between">
                    <span className="grid size-11 place-items-center rounded-xl bg-primary/10 text-primary">
                      <Icon className="size-5" />
                    </span>
                    <span className="text-sm font-bold text-muted-foreground/40 tabular-nums">0{index + 1}</span>
                  </div>
                  <h3 className="mt-4 text-base font-semibold">{step.title}</h3>
                  <p className="mt-1.5 text-sm leading-relaxed text-muted-foreground">{step.text}</p>
                </li>
              );
            })}
          </ol>
        </div>
      </section>

      {/* Features --------------------------------------------------------- */}
      <section id="features" className="scroll-mt-20 border-y bg-card py-20">
        <div className="mx-auto w-full max-w-6xl px-4 sm:px-6">
          <div className="mx-auto max-w-2xl text-center">
            <p className="text-xs font-semibold tracking-[0.16em] text-primary uppercase">Features</p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight sm:text-4xl">Everything a modern city team needs</h2>
            <p className="mt-4 text-base leading-relaxed text-muted-foreground">
              Thoughtful tools for residents, practical workflows for field crews, and clear oversight for managers and
              administrators.
            </p>
          </div>

          <div className="mt-12 grid gap-5 sm:grid-cols-2 lg:grid-cols-3">
            {features.map((feature) => {
              const Icon = feature.icon;
              return (
                <div key={feature.title} className="rounded-xl border bg-background/60 p-5 transition-shadow hover:shadow-card">
                  <span className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                    <Icon className="size-5" />
                  </span>
                  <h3 className="mt-4 text-base font-semibold">{feature.title}</h3>
                  <p className="mt-1.5 text-sm leading-relaxed text-muted-foreground">{feature.text}</p>
                </div>
              );
            })}
          </div>
        </div>
      </section>

      {/* For city teams --------------------------------------------------- */}
      <section id="for-teams" className="scroll-mt-20 py-20">
        <div className="mx-auto w-full max-w-6xl px-4 sm:px-6">
          <div className="mx-auto max-w-2xl text-center">
            <p className="text-xs font-semibold tracking-[0.16em] text-primary uppercase">For city teams</p>
            <h2 className="mt-3 text-3xl font-bold tracking-tight sm:text-4xl">A workspace for every role</h2>
            <p className="mt-4 text-base leading-relaxed text-muted-foreground">
              Each person sees exactly what they need — and nothing they should not.
            </p>
          </div>

          <div className="mt-12 grid gap-5 sm:grid-cols-2 lg:grid-cols-4">
            {roles.map((role) => {
              const Icon = role.icon;
              return (
                <div key={role.title} className="rounded-xl border bg-card p-5 shadow-card">
                  <div className="flex items-center gap-3">
                    <span className="grid size-10 place-items-center rounded-xl bg-sidebar text-sidebar-foreground">
                      <Icon className="size-5" />
                    </span>
                    <h3 className="text-base font-semibold">{role.title}</h3>
                  </div>
                  <ul className="mt-4 space-y-2.5">
                    {role.points.map((point) => (
                      <li key={point} className="flex items-start gap-2 text-sm text-muted-foreground">
                        <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-emerald-500" />
                        {point}
                      </li>
                    ))}
                  </ul>
                </div>
              );
            })}
          </div>
        </div>
      </section>

      {/* Closing call to action -------------------------------------------- */}
      <section className="px-4 pb-20 sm:px-6">
        <div className="relative mx-auto w-full max-w-6xl overflow-hidden rounded-3xl bg-sidebar px-6 py-14 text-center text-sidebar-foreground shadow-elevated sm:px-12">
          <div className="absolute inset-0 bg-dots opacity-30" aria-hidden="true" />
          <div className="absolute -top-24 left-1/2 size-72 -translate-x-1/2 rounded-full bg-primary/40 blur-3xl" aria-hidden="true" />
          <div className="relative mx-auto max-w-2xl">
            <Clock className="mx-auto size-8 text-amber-300" />
            <h2 className="mt-4 text-3xl font-bold tracking-tight sm:text-4xl">Spotted something that needs fixing?</h2>
            <p className="mt-3 text-base leading-relaxed text-sidebar-muted">
              Create a free account and report it in under a minute. Your report goes straight to the people who can act on
              it.
            </p>
            <div className="mt-7 flex flex-wrap justify-center gap-3">
              <Button asChild size="lg" className="bg-white text-sidebar hover:bg-white/90">
                <Link to="/register">
                  Report an issue <ArrowRight />
                </Link>
              </Button>
              <Button
                asChild
                size="lg"
                variant="outline"
                className="border-white/25 bg-transparent text-white hover:bg-white/10 hover:text-white"
              >
                <Link to="/login">I already have an account</Link>
              </Button>
            </div>
          </div>
        </div>
      </section>
    </div>
  );
}
