import { useEffect, useMemo, useRef, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  CheckCircle2,
  ExternalLink,
  ImagePlus,
  LocateFixed,
  MapPin,
  Search,
  TriangleAlert,
  X,
} from 'lucide-react';
import { toast } from 'sonner';
import { StatusBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { LocationPicker, type Coordinates } from '@/components/map/IssueMap';
import { Alert } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { FormField, Input, Select, Textarea } from '@/components/ui/input';
import { useLoad } from '@/hooks/useLoad';
import { errorMessage, isApiError } from '@/lib/api';
import { issuesApi, lookupsApi } from '@/lib/endpoints';
import type { DuplicateCandidate, IssuePriority } from '@/lib/types';
import { cn, formatFileSize, PRIORITIES, PRIORITY_META } from '@/lib/utils';

const ALLOWED_IMAGE_TYPES = ['image/jpeg', 'image/png', 'image/webp'];
/** Absolute server-side hard cap (independent of the configurable per-issue image size limit). */
const HARD_MAX_IMAGE_BYTES = 20 * 1024 * 1024;
/** Absolute server-side hard cap for images per issue. */
const MAX_PHOTOS = 10;

const PRIORITY_HINTS: Record<IssuePriority, string> = {
  Low: 'Minor inconvenience',
  Medium: 'Needs attention soon',
  High: 'Disrupting the area',
  Critical: 'Safety risk — act now',
};

interface PendingPhoto {
  id: string;
  file: File;
  previewUrl: string;
}

interface FieldErrors {
  title?: string;
  description?: string;
  categoryId?: string;
  address?: string;
  location?: string;
  photos?: string;
}

function newId(): string {
  return `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
}

export function ReportIssuePage() {
  const navigate = useNavigate();
  const categoriesState = useLoad(lookupsApi.categories);
  const categories = useMemo(() => (categoriesState.data ?? []).filter((category) => category.isActive), [categoriesState.data]);

  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [categoryId, setCategoryId] = useState('');
  const [priority, setPriority] = useState<IssuePriority>('Medium');
  const [address, setAddress] = useState('');
  const [location, setLocation] = useState<Coordinates | null>(null);
  const [manualLat, setManualLat] = useState('');
  const [manualLng, setManualLng] = useState('');
  const [photos, setPhotos] = useState<PendingPhoto[]>([]);
  const [errors, setErrors] = useState<FieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [locating, setLocating] = useState(false);

  const [duplicates, setDuplicates] = useState<DuplicateCandidate[] | null>(null);
  const [checkingDuplicates, setCheckingDuplicates] = useState(false);

  const photosRef = useRef(photos);
  photosRef.current = photos;
  useEffect(
    () => () => {
      for (const photo of photosRef.current) URL.revokeObjectURL(photo.previewUrl);
    },
    [],
  );

  const clearError = (field: keyof FieldErrors) => setErrors((current) => ({ ...current, [field]: undefined }));

  const applyLocation = (coords: Coordinates) => {
    setLocation(coords);
    setManualLat(coords.latitude.toFixed(6));
    setManualLng(coords.longitude.toFixed(6));
    clearError('location');
    setDuplicates(null);
  };

  const applyManualCoordinates = () => {
    const latitude = Number(manualLat);
    const longitude = Number(manualLng);
    if (manualLat.trim() === '' || manualLng.trim() === '' || Number.isNaN(latitude) || Number.isNaN(longitude)) {
      setErrors((current) => ({ ...current, location: 'Enter both a latitude and a longitude as decimal numbers.' }));
      return;
    }
    if (latitude < -90 || latitude > 90) {
      setErrors((current) => ({ ...current, location: 'Latitude must be between -90 and 90.' }));
      return;
    }
    if (longitude < -180 || longitude > 180) {
      setErrors((current) => ({ ...current, location: 'Longitude must be between -180 and 180.' }));
      return;
    }
    applyLocation({ latitude, longitude });
  };

  const useCurrentLocation = () => {
    if (!('geolocation' in navigator)) {
      toast.error('Location services are not available in this browser.', { description: 'Click the map to set the location instead.' });
      return;
    }
    setLocating(true);
    navigator.geolocation.getCurrentPosition(
      (position) => {
        setLocating(false);
        applyLocation({ latitude: position.coords.latitude, longitude: position.coords.longitude });
        toast.success('Location set to your current position.');
      },
      (error) => {
        setLocating(false);
        toast.error(
          error.code === error.PERMISSION_DENIED
            ? 'Location permission was denied. Click the map to set the location instead.'
            : 'Unable to determine your current location. Click the map to set it instead.',
        );
      },
      { enableHighAccuracy: true, timeout: 10000, maximumAge: 60000 },
    );
  };

  const addPhotos = (fileList: FileList | null) => {
    if (!fileList || fileList.length === 0) return;
    const next = [...photos];
    let photoError: string | undefined;

    for (const file of Array.from(fileList)) {
      if (!ALLOWED_IMAGE_TYPES.includes(file.type)) {
        photoError ??= `"${file.name}" is not supported. Use JPEG, PNG or WebP images.`;
        continue;
      }
      if (file.size > HARD_MAX_IMAGE_BYTES) {
        photoError ??= `"${file.name}" is larger than 20 MB and cannot be uploaded.`;
        continue;
      }
      if (next.length >= MAX_PHOTOS) {
        photoError ??= `You can attach at most ${MAX_PHOTOS} photos.`;
        break;
      }
      next.push({ id: newId(), file, previewUrl: URL.createObjectURL(file) });
    }

    setPhotos(next);
    setErrors((current) => ({ ...current, photos: photoError }));
  };

  const removePhoto = (id: string) => {
    setPhotos((current) => {
      const removed = current.find((photo) => photo.id === id);
      if (removed) URL.revokeObjectURL(removed.previewUrl);
      return current.filter((photo) => photo.id !== id);
    });
    clearError('photos');
  };

  const canCheckDuplicates = Boolean(categoryId && title.trim().length >= 3 && description.trim().length >= 10 && location);

  const checkDuplicates = async () => {
    if (!location || !canCheckDuplicates) return;
    setCheckingDuplicates(true);
    try {
      const result = await issuesApi.checkDuplicates({
        categoryId,
        latitude: location.latitude,
        longitude: location.longitude,
        title: title.trim(),
        description: description.trim(),
      });
      setDuplicates(result);
    } catch (caught) {
      toast.error(errorMessage(caught, 'Unable to check for similar reports right now.'));
    } finally {
      setCheckingDuplicates(false);
    }
  };

  const validate = (): FieldErrors => {
    const next: FieldErrors = {};
    if (title.trim().length < 5 || title.trim().length > 150) next.title = 'Give your report a title between 5 and 150 characters.';
    if (description.trim().length < 20 || description.trim().length > 4000) next.description = 'Describe the problem in 20 to 4000 characters.';
    if (!categoryId) next.categoryId = 'Choose the category that fits best.';
    if (address.trim().length < 3 || address.trim().length > 300) next.address = 'Enter a landmark or address between 3 and 300 characters.';
    if (!location) next.location = 'Mark the exact location on the map.';
    if (photos.length > MAX_PHOTOS) next.photos = `You can attach at most ${MAX_PHOTOS} photos.`;
    return next;
  };

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const nextErrors = validate();
    setErrors(nextErrors);
    setFormError(null);

    if (Object.values(nextErrors).some(Boolean)) {
      setFormError('Please correct the highlighted fields before submitting.');
      return;
    }
    if (!location) return;

    setSubmitting(true);
    try {
      const result = await issuesApi.create({
        title: title.trim(),
        description: description.trim(),
        categoryId,
        priority,
        latitude: location.latitude,
        longitude: location.longitude,
        address: address.trim(),
      });

      let uploadWarning: string | null = null;
      if (photos.length > 0) {
        try {
          await issuesApi.uploadImages(result.issue.id, photos.map((photo) => photo.file));
        } catch (caught) {
          uploadWarning = errorMessage(caught, 'Your photos could not be uploaded.');
        }
      }

      toast.success(`Report ${result.issue.referenceNumber} submitted.`, {
        description: 'The responsible department has been notified.',
      });
      if (uploadWarning) {
        toast.warning('Your report was saved, but the photos could not be uploaded.', { description: uploadWarning });
      }

      navigate(`/issues/${result.issue.id}`, {
        replace: true,
        state: { justCreated: true, possibleDuplicates: result.possibleDuplicates, uploadWarning },
      });
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: FieldErrors = {
          title: caught.fieldError('title'),
          description: caught.fieldError('description'),
          categoryId: caught.fieldError('categoryId'),
          address: caught.fieldError('address'),
          location: caught.fieldError('latitude') ?? caught.fieldError('longitude'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to submit your report right now. Please try again.'));
    } finally {
      setSubmitting(false);
    }
  };

  const selectedCategory = categories.find((category) => category.id === categoryId);

  return (
    <div>
      <PageHeader
        backTo={{ to: '/my-reports', label: 'Back to my reports' }}
        title="Report an issue"
        description="Tell us what is wrong and where. Clear details and a precise location help the right team fix it faster."
      />

      <form onSubmit={handleSubmit} className="grid gap-5 xl:grid-cols-[minmax(0,1fr)_360px]" noValidate>
        <div className="space-y-5">
          {/* Problem details ------------------------------------------------ */}
          <Card>
            <CardHeader>
              <CardTitle>What is the problem?</CardTitle>
              <CardDescription>Start with the category, then describe what you see.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <div className="grid gap-4 sm:grid-cols-2">
                <FormField label="Category" htmlFor="report-category" required error={errors.categoryId}>
                  <Select
                    id="report-category"
                    value={categoryId}
                    disabled={categoriesState.loading && categories.length === 0}
                    onChange={(event) => {
                      setCategoryId(event.target.value);
                      clearError('categoryId');
                      setDuplicates(null);
                    }}
                    aria-invalid={Boolean(errors.categoryId)}
                  >
                    <option value="">{categoriesState.loading ? 'Loading categories…' : 'Select a category'}</option>
                    {categories.map((category) => (
                      <option key={category.id} value={category.id}>
                        {category.name}
                      </option>
                    ))}
                  </Select>
                </FormField>

                <FormField label="Title" htmlFor="report-title" required error={errors.title}>
                  <Input
                    id="report-title"
                    placeholder="e.g. Deep pothole on Galle Road"
                    maxLength={150}
                    value={title}
                    onChange={(event) => {
                      setTitle(event.target.value);
                      clearError('title');
                      setDuplicates(null);
                    }}
                    aria-invalid={Boolean(errors.title)}
                  />
                </FormField>
              </div>

              {categoriesState.error ? (
                <Alert variant="warning" title="Categories could not be loaded">
                  {categoriesState.error}{' '}
                  <button type="button" className="font-semibold underline" onClick={categoriesState.reload}>
                    Try again
                  </button>
                </Alert>
              ) : null}

              <fieldset>
                <legend className="mb-2 text-sm font-medium text-foreground">
                  Priority<span className="ml-0.5 text-destructive">*</span>
                </legend>
                <div className="grid grid-cols-2 gap-2 sm:grid-cols-4" role="radiogroup" aria-label="Priority">
                  {PRIORITIES.map((value) => {
                    const meta = PRIORITY_META[value];
                    const active = priority === value;
                    return (
                      <button
                        key={value}
                        type="button"
                        role="radio"
                        aria-checked={active}
                        onClick={() => setPriority(value)}
                        className={cn(
                          'rounded-xl border p-3 text-left transition-all outline-none focus-visible:ring-2 focus-visible:ring-ring/60',
                          active ? 'border-primary bg-primary/[0.06] shadow-sm ring-1 ring-primary/30' : 'border-border bg-card hover:border-primary/30 hover:bg-muted/40',
                        )}
                      >
                        <span className="flex items-center gap-2 text-sm font-semibold text-foreground">
                          <span className={cn('size-2 rounded-full', meta.dot)} aria-hidden="true" />
                          {meta.label}
                        </span>
                        <span className="mt-1 block text-[11px] leading-snug text-muted-foreground">{PRIORITY_HINTS[value]}</span>
                      </button>
                    );
                  })}
                </div>
              </fieldset>

              <FormField
                label="Description"
                htmlFor="report-description"
                required
                error={errors.description}
                hint="What is wrong, how long has it been like this, and who is affected?"
              >
                <Textarea
                  id="report-description"
                  rows={6}
                  maxLength={4000}
                  placeholder="Describe the problem in as much detail as you can…"
                  value={description}
                  onChange={(event) => {
                    setDescription(event.target.value);
                    clearError('description');
                    setDuplicates(null);
                  }}
                  aria-invalid={Boolean(errors.description)}
                />
                <p className="text-right text-[11px] text-muted-foreground">{description.length}/4000 characters</p>
              </FormField>
            </CardContent>
          </Card>

          {/* Location ------------------------------------------------------ */}
          <Card>
            <CardHeader>
              <CardTitle>Where is it?</CardTitle>
              <CardDescription>Click the map to drop a pin, drag it to adjust, or use your current position.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <LocationPicker value={location} onChange={applyLocation} />

              <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
                <p className="flex items-center gap-1.5 text-xs text-muted-foreground">
                  <MapPin className="size-3.5 shrink-0" aria-hidden="true" />
                  {location ? (
                    <>
                      Selected: <span className="font-mono font-medium text-foreground">{location.latitude.toFixed(5)}, {location.longitude.toFixed(5)}</span>
                    </>
                  ) : (
                    'No location selected yet.'
                  )}
                </p>
                <Button type="button" variant="outline" size="sm" onClick={useCurrentLocation} loading={locating}>
                  {!locating ? <LocateFixed /> : null}
                  {locating ? 'Finding you…' : 'Use my current location'}
                </Button>
              </div>

              {errors.location ? (
                <Alert variant="danger" title="Location needed">
                  {errors.location}
                </Alert>
              ) : null}

              <details className="group rounded-xl border bg-muted/30 px-4 py-3">
                <summary className="cursor-pointer text-sm font-medium text-foreground select-none">Enter coordinates manually</summary>
                <div className="mt-3 flex flex-col gap-3 sm:flex-row sm:items-end">
                  <div className="flex-1 space-y-1.5">
                    <label htmlFor="manual-lat" className="text-xs font-medium text-muted-foreground">
                      Latitude
                    </label>
                    <Input id="manual-lat" inputMode="decimal" placeholder="e.g. 6.927100" value={manualLat} onChange={(event) => setManualLat(event.target.value)} />
                  </div>
                  <div className="flex-1 space-y-1.5">
                    <label htmlFor="manual-lng" className="text-xs font-medium text-muted-foreground">
                      Longitude
                    </label>
                    <Input id="manual-lng" inputMode="decimal" placeholder="e.g. 79.861200" value={manualLng} onChange={(event) => setManualLng(event.target.value)} />
                  </div>
                  <Button type="button" variant="secondary" onClick={applyManualCoordinates}>
                    Apply coordinates
                  </Button>
                </div>
              </details>

              <FormField
                label="Address or landmark"
                htmlFor="report-address"
                required
                error={errors.address}
                hint="Helpful for crews: street name, nearest junction or a recognisable landmark."
              >
                <Input
                  id="report-address"
                  maxLength={300}
                  placeholder="e.g. Galle Road, opposite the market entrance, Colombo 03"
                  value={address}
                  onChange={(event) => {
                    setAddress(event.target.value);
                    clearError('address');
                  }}
                  aria-invalid={Boolean(errors.address)}
                />
              </FormField>
            </CardContent>
          </Card>

          {/* Photos -------------------------------------------------------- */}
          <Card>
            <CardHeader>
              <CardTitle>Photos (optional)</CardTitle>
              <CardDescription>Pictures make the problem clearer. JPEG, PNG or WebP, up to {MAX_PHOTOS} photos.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              <div>
                <label
                  htmlFor="report-photos"
                  className="flex cursor-pointer flex-col items-center justify-center gap-2 rounded-xl border border-dashed bg-muted/30 px-4 py-6 text-center transition-colors hover:border-primary/40 hover:bg-primary/[0.03]"
                >
                  <span className="grid size-10 place-items-center rounded-xl bg-primary/10 text-primary">
                    <ImagePlus className="size-5" />
                  </span>
                  <span className="text-sm font-medium text-foreground">Click to choose photos</span>
                  <span className="text-xs text-muted-foreground">You can also add photos after submitting the report.</span>
                </label>
                <input
                  id="report-photos"
                  type="file"
                  accept={ALLOWED_IMAGE_TYPES.join(',')}
                  multiple
                  className="sr-only"
                  onChange={(event) => {
                    addPhotos(event.target.files);
                    event.target.value = '';
                  }}
                />
              </div>

              {errors.photos ? <Alert variant="warning">{errors.photos}</Alert> : null}

              {photos.length > 0 ? (
                <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3">
                  {photos.map((photo) => (
                    <li key={photo.id} className="group relative overflow-hidden rounded-xl border bg-muted">
                      <img src={photo.previewUrl} alt={photo.file.name} className="aspect-[4/3] w-full object-cover" />
                      <button
                        type="button"
                        onClick={() => removePhoto(photo.id)}
                        className="absolute top-1.5 right-1.5 grid size-7 place-items-center rounded-full bg-slate-950/70 text-white transition-colors hover:bg-destructive focus-visible:ring-2 focus-visible:ring-white"
                        aria-label={`Remove ${photo.file.name}`}
                      >
                        <X className="size-3.5" />
                      </button>
                      <div className="absolute inset-x-0 bottom-0 bg-gradient-to-t from-slate-950/80 to-transparent px-2 pt-6 pb-1.5">
                        <p className="truncate text-[11px] font-medium text-white">{photo.file.name}</p>
                        <p className="text-[10px] text-white/75">{formatFileSize(photo.file.size)}</p>
                      </div>
                    </li>
                  ))}
                </ul>
              ) : null}
            </CardContent>
          </Card>
        </div>

        {/* Sidebar ---------------------------------------------------------- */}
        <div className="space-y-5 xl:sticky xl:top-24 xl:self-start">
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <Search className="size-4 text-primary" /> Similar reports nearby
              </CardTitle>
              <CardDescription>Check whether someone has already reported the same problem before you submit.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-3">
              <Button type="button" variant="outline" className="w-full" onClick={() => void checkDuplicates()} loading={checkingDuplicates} disabled={!canCheckDuplicates}>
                {!checkingDuplicates ? <Search /> : null}
                {checkingDuplicates ? 'Checking…' : 'Check for similar reports'}
              </Button>
              {!canCheckDuplicates ? (
                <p className="text-xs leading-relaxed text-muted-foreground">
                  Add a category, title, description and location to run the duplicate check. The same check also runs automatically when you submit.
                </p>
              ) : null}

              {duplicates !== null ? (
                duplicates.length === 0 ? (
                  <Alert variant="success" title="Nothing similar found">
                    No nearby reports look like this one. Go ahead and submit it.
                  </Alert>
                ) : (
                  <div className="space-y-2.5">
                    <Alert variant="warning" title={`${duplicates.length} similar ${duplicates.length === 1 ? 'report' : 'reports'} nearby`}>
                      If one of these is the same problem, open it and add your details there instead of creating a duplicate.
                    </Alert>
                    <ul className="space-y-2">
                      {duplicates.map((candidate) => (
                        <li key={candidate.issueId} className="rounded-xl border bg-background/60 p-3">
                          <div className="flex items-center justify-between gap-2">
                            <span className="font-mono text-[11px] font-semibold text-primary">{candidate.referenceNumber}</span>
                            <StatusBadge status={candidate.status} />
                          </div>
                          <p className="mt-1 text-sm font-medium leading-snug text-foreground">{candidate.title}</p>
                          <p className="mt-0.5 text-xs text-muted-foreground">{candidate.address}</p>
                          <div className="mt-2 flex flex-wrap items-center justify-between gap-2 text-[11px] text-muted-foreground">
                            <span>
                              {Math.round(candidate.distanceMeters)} m away · {Math.round(candidate.similarityScore * 100)}% similar
                            </span>
                            <a
                              href={`/issues/${candidate.issueId}`}
                              target="_blank"
                              rel="noreferrer"
                              className="inline-flex items-center gap-1 font-semibold text-primary hover:underline"
                            >
                              View report <ExternalLink className="size-3" />
                            </a>
                          </div>
                        </li>
                      ))}
                    </ul>
                    <Button type="button" variant="ghost" size="sm" className="w-full" onClick={() => setDuplicates(null)}>
                      Dismiss results
                    </Button>
                  </div>
                )
              ) : null}
            </CardContent>
          </Card>

          <Card>
            <CardHeader>
              <CardTitle>Submit your report</CardTitle>
              <CardDescription>You will be notified as soon as the department reviews it.</CardDescription>
            </CardHeader>
            <CardContent className="space-y-4">
              {formError ? (
                <Alert variant="danger" title="Your report was not submitted">
                  {formError}
                </Alert>
              ) : null}

              <dl className="space-y-2 text-sm">
                <div className="flex items-start justify-between gap-3">
                  <dt className="text-muted-foreground">Category</dt>
                  <dd className="max-w-[60%] text-right font-medium text-foreground">{selectedCategory?.name ?? '—'}</dd>
                </div>
                <div className="flex items-start justify-between gap-3">
                  <dt className="text-muted-foreground">Priority</dt>
                  <dd className="font-medium text-foreground">{PRIORITY_META[priority].label}</dd>
                </div>
                <div className="flex items-start justify-between gap-3">
                  <dt className="text-muted-foreground">Location</dt>
                  <dd className="text-right font-medium text-foreground">
                    {location ? (
                      <span className="font-mono text-xs">
                        {location.latitude.toFixed(4)}, {location.longitude.toFixed(4)}
                      </span>
                    ) : (
                      <span className="inline-flex items-center gap-1 text-amber-700">
                        <TriangleAlert className="size-3.5" /> Not set
                      </span>
                    )}
                  </dd>
                </div>
                <div className="flex items-start justify-between gap-3">
                  <dt className="text-muted-foreground">Photos</dt>
                  <dd className="font-medium text-foreground">{photos.length === 0 ? 'None' : photos.length}</dd>
                </div>
              </dl>

              <Button type="submit" size="lg" className="w-full" loading={submitting}>
                {submitting ? 'Submitting report…' : 'Submit report'}
              </Button>

              <p className="flex items-start gap-2 text-xs leading-relaxed text-muted-foreground">
                <CheckCircle2 className="mt-0.5 size-3.5 shrink-0 text-emerald-500" aria-hidden="true" />
                After you submit, a department manager reviews the report. You can follow and comment on it at any time from{' '}
                <Link to="/my-reports" className="font-medium text-primary hover:underline">
                  My reports
                </Link>
                .
              </p>
            </CardContent>
          </Card>
        </div>
      </form>
    </div>
  );
}
