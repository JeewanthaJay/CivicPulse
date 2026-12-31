import { useEffect, useMemo, useState, type FormEvent } from 'react';
import { RefreshCw, RotateCcw, Save, Settings2, SlidersHorizontal } from 'lucide-react';
import { toast } from 'sonner';
import { PageHeader } from '@/components/common/PageHeader';
import { ErrorState, LoadingBlock } from '@/components/common/States';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { FormField, Input } from '@/components/ui/input';
import { useLoad } from '@/hooks/useLoad';
import { errorMessage, isApiError } from '@/lib/api';
import { adminApi } from '@/lib/endpoints';
import type { SystemSetting } from '@/lib/types';
import { formatDateTime } from '@/lib/utils';

interface SettingMeta {
  label: string;
  group: 'duplicate' | 'issues';
  unit?: string;
  min: number;
  max: number;
  step: number;
  help: string;
}

/**
 * Human-friendly labels and the same bounds the API enforces. The backend remains the source of truth; these
 * rules only give immediate feedback before a request is sent.
 */
const SETTING_META: Record<string, SettingMeta> = {
  'DuplicateDetection.MaxDistanceMeters': {
    label: 'Maximum duplicate distance',
    group: 'duplicate',
    unit: 'metres',
    min: 10,
    max: 5000,
    step: 10,
    help: 'Reports further apart than this are never considered possible duplicates.',
  },
  'DuplicateDetection.MinTextSimilarity': {
    label: 'Minimum text similarity',
    group: 'duplicate',
    unit: '0.05 – 0.95',
    min: 0.05,
    max: 0.95,
    step: 0.05,
    help: 'Combined title and description similarity required before a nearby report is suggested as a duplicate.',
  },
  'DuplicateDetection.CandidateWindowDays': {
    label: 'Candidate window',
    group: 'duplicate',
    unit: 'days',
    min: 1,
    max: 365,
    step: 1,
    help: 'Only active issues reported within this many days are checked as duplicate candidates.',
  },
  'DuplicateDetection.MaxCandidates': {
    label: 'Maximum suggestions',
    group: 'duplicate',
    unit: 'reports',
    min: 1,
    max: 20,
    step: 1,
    help: 'Upper limit on the number of possible duplicates shown for a report.',
  },
  'Issues.MaxImagesPerIssue': {
    label: 'Maximum images per issue',
    group: 'issues',
    unit: 'images',
    min: 1,
    max: 10,
    step: 1,
    help: 'How many photos a resident or staff member may attach to a single report.',
  },
  'Issues.MaxImageSizeMb': {
    label: 'Maximum image size',
    group: 'issues',
    unit: 'MB',
    min: 1,
    max: 20,
    step: 1,
    help: 'Largest single image upload accepted by the API.',
  },
  'Issues.ReopenWindowDays': {
    label: 'Reopen window',
    group: 'issues',
    unit: 'days',
    min: 1,
    max: 90,
    step: 1,
    help: 'How long after resolution a resident may reopen their issue if the fix was inadequate.',
  },
};

const GROUPS: { id: SettingMeta['group']; title: string; description: string }[] = [
  {
    id: 'duplicate',
    title: 'Duplicate detection',
    description: 'Tune how CivicPulse suggests possible duplicate reports. Suggestions are always reviewed by a person — reports are never merged automatically.',
  },
  {
    id: 'issues',
    title: 'Issue reporting & resolution',
    description: 'Limits and time windows applied when residents attach evidence, submit reports and respond to resolutions.',
  },
];

type FieldErrors = Record<string, string>;

function fallbackMeta(setting: SystemSetting): SettingMeta {
  return {
    label: setting.key,
    group: setting.key.startsWith('DuplicateDetection.') ? 'duplicate' : 'issues',
    min: Number.NEGATIVE_INFINITY,
    max: Number.POSITIVE_INFINITY,
    step: 1,
    help: setting.description,
  };
}

function validateSetting(setting: SystemSetting, meta: SettingMeta, rawValue: string): string | undefined {
  const value = rawValue.trim();
  if (!value) return 'A value is required.';

  if (setting.valueType === 'int') {
    if (!/^-?\d+$/.test(value)) return 'Enter a whole number.';
    const parsed = Number.parseInt(value, 10);
    if (parsed < meta.min || parsed > meta.max) return `Enter a value between ${meta.min} and ${meta.max}.`;
    return undefined;
  }

  if (setting.valueType === 'double') {
    if (!/^-?\d+(\.\d+)?$/.test(value)) return 'Enter a decimal number (for example 0.45).';
    const parsed = Number.parseFloat(value);
    if (Number.isNaN(parsed) || parsed < meta.min || parsed > meta.max) {
      return `Enter a value between ${meta.min} and ${meta.max}.`;
    }
    return undefined;
  }

  return value.length > 500 ? 'The value cannot exceed 500 characters.' : undefined;
}

/** Maps API field keys such as "Values[0].Value" back to the setting key when the server rejects a value. */
function serverFieldError(setting: SystemSetting, caught: unknown): string | undefined {
  if (!isApiError(caught) || !caught.errors) return undefined;
  const entries = Object.entries(caught.errors);
  const byKey = entries.find(([key]) => key.toLowerCase().includes(setting.key.toLowerCase()));
  if (byKey) return byKey[1][0];

  const index = Object.keys(fieldOrderRef).indexOf(setting.key);
  if (index >= 0) {
    const byIndex = entries.find(([key]) => key.includes(`[${index}]`));
    if (byIndex) return byIndex[1][0];
  }
  return undefined;
}

// Filled in during render so serverFieldError can resolve indexed validation keys.
const fieldOrderRef: Record<string, number> = {};

function SettingsForm({
  settings,
  onSaved,
  onDirtyChange,
}: {
  settings: SystemSetting[];
  onSaved: () => void;
  onDirtyChange: (dirty: boolean) => void;
}) {
  const initialValues = useMemo(() => Object.fromEntries(settings.map((setting) => [setting.key, setting.value])), [settings]);
  const [values, setValues] = useState<Record<string, string>>(initialValues);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  // Track the current server values so a reload after saving doesn't wipe in-progress edits unexpectedly.
  const [baseValues, setBaseValues] = useState<Record<string, string>>(initialValues);
  useEffect(() => {
    setBaseValues((current) => {
      const same = Object.keys(initialValues).every((key) => current[key] === initialValues[key]);
      if (same) return current;
      setValues((draft) => {
        const next = { ...draft };
        for (const key of Object.keys(initialValues)) {
          // Sync fields the user has not modified, and adopt server values for fields that disappeared.
          if (next[key] === undefined || next[key] === current[key]) next[key] = initialValues[key];
        }
        return next;
      });
      return initialValues;
    });
  }, [initialValues]);

  settings.forEach((setting, index) => {
    fieldOrderRef[setting.key] = index;
  });

  const changedSettings = useMemo(
    () => settings.filter((setting) => (values[setting.key] ?? '') !== (baseValues[setting.key] ?? '')),
    [settings, values, baseValues],
  );
  const dirty = changedSettings.length > 0;

  useEffect(() => {
    onDirtyChange(dirty);
  }, [dirty, onDirtyChange]);

  // Warn before closing the tab with unsaved configuration changes.
  useEffect(() => {
    if (!dirty) return;
    const handler = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', handler);
    return () => window.removeEventListener('beforeunload', handler);
  }, [dirty]);

  const updateValue = (setting: SystemSetting, value: string) => {
    setValues((current) => ({ ...current, [setting.key]: value }));
    setErrors((current) => {
      if (!current[setting.key]) return current;
      const next = { ...current };
      delete next[setting.key];
      return next;
    });
    setFormError(null);
  };

  const handleReset = () => {
    setValues(baseValues);
    setErrors({});
    setFormError(null);
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!dirty) return;

    const nextErrors: FieldErrors = {};
    for (const setting of changedSettings) {
      const meta = SETTING_META[setting.key] ?? fallbackMeta(setting);
      const error = validateSetting(setting, meta, values[setting.key] ?? '');
      if (error) nextErrors[setting.key] = error;
    }
    setErrors(nextErrors);
    if (Object.keys(nextErrors).length > 0) {
      setFormError('Please correct the highlighted settings before saving.');
      return;
    }

    setSaving(true);
    setFormError(null);
    try {
      const updated = await adminApi.updateSettings(
        changedSettings.map((setting) => ({ key: setting.key, value: (values[setting.key] ?? '').trim() })),
      );
      const savedValues = Object.fromEntries(updated.map((setting) => [setting.key, setting.value]));
      setValues((current) => ({ ...current, ...savedValues }));
      setBaseValues((current) => ({ ...current, ...savedValues }));
      toast.success('Settings saved.', {
        description: `${changedSettings.length} ${changedSettings.length === 1 ? 'setting was' : 'settings were'} updated. Changes apply to new requests immediately.`,
      });
      onSaved();
    } catch (caught) {
      const mapped: FieldErrors = {};
      for (const setting of changedSettings) {
        const message = serverFieldError(setting, caught);
        if (message) mapped[setting.key] = message;
      }
      if (Object.keys(mapped).length > 0) {
        setErrors(mapped);
        setFormError('The server rejected some values. Please review the highlighted settings.');
        return;
      }
      setFormError(errorMessage(caught, 'Unable to save settings right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <form onSubmit={handleSubmit} noValidate className="space-y-6">
      {formError ? <Alert variant="danger">{formError}</Alert> : null}

      {GROUPS.map((group) => {
        const groupSettings = settings.filter((setting) => (SETTING_META[setting.key] ?? fallbackMeta(setting)).group === group.id);
        if (groupSettings.length === 0) return null;

        return (
          <Card key={group.id}>
            <CardHeader>
              <div className="flex items-start gap-3">
                <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
                  {group.id === 'duplicate' ? <SlidersHorizontal className="size-5" aria-hidden="true" /> : <Settings2 className="size-5" aria-hidden="true" />}
                </span>
                <div>
                  <CardTitle>{group.title}</CardTitle>
                  <CardDescription className="mt-1 leading-relaxed">{group.description}</CardDescription>
                </div>
              </div>
            </CardHeader>
            <CardContent>
              <div className="grid gap-5 md:grid-cols-2">
                {groupSettings.map((setting) => {
                  const meta = SETTING_META[setting.key] ?? fallbackMeta(setting);
                  const value = values[setting.key] ?? '';
                  const changed = value !== (baseValues[setting.key] ?? '');
                  const inputId = `setting-${setting.key.replace(/[^a-zA-Z0-9]/g, '-')}`;

                  return (
                    <FormField
                      key={setting.key}
                      htmlFor={inputId}
                      label={
                        <span className="flex items-center gap-2">
                          {meta.label}
                          {changed ? (
                            <span className="rounded-full bg-amber-100 px-2 py-0.5 text-[10px] font-semibold tracking-wide text-amber-800 uppercase">
                              Modified
                            </span>
                          ) : null}
                        </span>
                      }
                      error={errors[setting.key]}
                      hint={
                        <>
                          {meta.help}
                          {meta.unit ? <> Unit: {meta.unit}.</> : null} Allowed range: {meta.min}–{meta.max}.
                        </>
                      }
                    >
                      <div className="flex items-stretch gap-2">
                        <Input
                          id={inputId}
                          type="number"
                          inputMode={setting.valueType === 'int' ? 'numeric' : 'decimal'}
                          min={meta.min}
                          max={meta.max}
                          step={meta.step}
                          value={value}
                          disabled={saving}
                          onChange={(event) => updateValue(setting, event.target.value)}
                          aria-invalid={Boolean(errors[setting.key])}
                          aria-describedby={`${inputId}-meta`}
                          className="max-w-48"
                        />
                        {meta.unit ? (
                          <span
                            id={`${inputId}-meta`}
                            className="inline-flex h-10 items-center rounded-lg border bg-muted/40 px-3 text-xs font-medium text-muted-foreground"
                          >
                            {meta.unit}
                          </span>
                        ) : null}
                      </div>
                    </FormField>
                  );
                })}
              </div>
            </CardContent>
          </Card>
        );
      })}

      <div className="sticky bottom-4 z-10 flex flex-col gap-3 rounded-xl border bg-card/95 p-4 shadow-elevated backdrop-blur sm:flex-row sm:items-center sm:justify-between">
        <p className="text-xs leading-relaxed text-muted-foreground">
          {dirty
            ? `${changedSettings.length} unsaved ${changedSettings.length === 1 ? 'change' : 'changes'}. Settings are validated on the server before they are applied.`
            : 'All settings match the values currently used by the platform.'}
        </p>
        <div className="flex shrink-0 items-center gap-2">
          <Button variant="outline" onClick={handleReset} disabled={!dirty || saving}>
            <RotateCcw /> Discard changes
          </Button>
          <Button type="submit" loading={saving} disabled={!dirty}>
            {!saving ? <Save /> : null}
            {saving ? 'Saving…' : 'Save changes'}
          </Button>
        </div>
      </div>
    </form>
  );
}

export function SettingsPage() {
  const { data, loading, error, reload } = useLoad(adminApi.settings);
  const [dirty, setDirty] = useState(false);
  const [refreshing, setRefreshing] = useState(false);

  const settings = useMemo(() => data ?? [], [data]);
  const lastUpdated = useMemo(() => {
    if (settings.length === 0) return null;
    return settings
      .map((setting) => setting.updatedAt)
      .filter(Boolean)
      .sort()
      .at(-1);
  }, [settings]);

  const handleRefresh = () => {
    if (dirty && !window.confirm('Refreshing will discard your unsaved changes. Continue?')) return;
    setRefreshing(true);
    reload();
    window.setTimeout(() => setRefreshing(false), 600);
  };

  return (
    <div>
      <PageHeader
        title="System settings"
        description="Runtime configuration for duplicate detection and issue handling. Changes are audited and take effect immediately."
        actions={
          <Button variant="outline" onClick={handleRefresh} disabled={loading || refreshing}>
            <RefreshCw className={loading || refreshing ? 'animate-spin' : undefined} /> Refresh
          </Button>
        }
      />

      {error && !data ? (
        <ErrorState message={error} onRetry={reload} />
      ) : loading && !data ? (
        <LoadingBlock label="Loading system settings…" />
      ) : data && settings.length === 0 ? (
        <Alert variant="warning" title="No configurable settings found">
          The API did not return any system settings. Run the database initializer or contact the platform team.
        </Alert>
      ) : data ? (
        <div className="space-y-4">
          {error ? (
            <Alert variant="danger" title="Couldn't refresh settings">
              {error}
            </Alert>
          ) : null}

          <Alert variant="info" title="How these settings are used">
            Values are stored in the database and read on every request by the API. Every change is recorded in the
            audit log with your account and the time it was made.
            {lastUpdated ? (
              <>
                {' '}
                Last updated <span className="font-medium">{formatDateTime(lastUpdated)}</span>.
              </>
            ) : null}
          </Alert>

          <SettingsForm settings={settings} onSaved={reload} onDirtyChange={setDirty} />
        </div>
      ) : null}
    </div>
  );
}
