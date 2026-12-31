import { useMemo, useState, type FormEvent } from 'react';
import { Pencil, PlusCircle, RefreshCw, Tags } from 'lucide-react';
import { toast } from 'sonner';
import { ActiveBadge } from '@/components/common/IssueBadges';
import { PageHeader } from '@/components/common/PageHeader';
import { EmptyState, ErrorState, ListSkeleton } from '@/components/common/States';
import { Alert, Toggle } from '@/components/ui/feedback';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog';
import { FormField, Input, Textarea } from '@/components/ui/input';
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow, TableWrap } from '@/components/ui/table';
import { useLoad } from '@/hooks/useLoad';
import { errorMessage, isApiError } from '@/lib/api';
import { adminApi } from '@/lib/endpoints';
import type { AdminCategory } from '@/lib/types';
import { cn, formatNumber } from '@/lib/utils';

type CategoryDialogMode = { type: 'create' } | { type: 'edit'; category: AdminCategory };

interface CategoryFieldErrors {
  name?: string;
  description?: string;
}

function CategoryFormDialog({
  mode,
  onOpenChange,
  onSaved,
}: {
  mode: CategoryDialogMode;
  onOpenChange: (open: boolean) => void;
  onSaved: () => void;
}) {
  const editing = mode.type === 'edit' ? mode.category : null;

  const [name, setName] = useState(editing?.name ?? '');
  const [description, setDescription] = useState(editing?.description ?? '');
  const [isActive, setIsActive] = useState(editing?.isActive ?? true);
  const [errors, setErrors] = useState<CategoryFieldErrors>({});
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const clearError = (field: keyof CategoryFieldErrors) => setErrors((current) => ({ ...current, [field]: undefined }));

  const handleSubmit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const next: CategoryFieldErrors = {};
    const trimmedName = name.trim();
    if (trimmedName.length < 2 || trimmedName.length > 100) next.name = 'The category name must be between 2 and 100 characters.';
    if (description.trim().length > 500) next.description = 'The description cannot exceed 500 characters.';
    setErrors(next);
    setFormError(null);
    if (Object.values(next).some(Boolean)) {
      setFormError('Please correct the highlighted fields.');
      return;
    }

    const payload = { name: trimmedName, description: description.trim() || null };
    setSaving(true);
    try {
      if (editing) {
        const saved = await adminApi.updateCategory(editing.id, { ...payload, isActive });
        toast.success('Category updated.', { description: `${saved.name} was saved.` });
      } else {
        const saved = await adminApi.createCategory(payload);
        toast.success('Category created.', { description: `${saved.name} can now be chosen by residents when reporting.` });
      }
      onSaved();
      onOpenChange(false);
    } catch (caught) {
      if (isApiError(caught) && caught.errors) {
        const mapped: CategoryFieldErrors = {
          name: caught.fieldError('name'),
          description: caught.fieldError('description'),
        };
        if (Object.values(mapped).some(Boolean)) {
          setErrors(mapped);
          setFormError('Please correct the highlighted fields.');
          return;
        }
      }
      setFormError(errorMessage(caught, 'Unable to save this category right now. Please try again.'));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => (!saving ? onOpenChange(open) : undefined)}>
      <DialogContent className="max-w-lg">
        <DialogHeader>
          <DialogTitle>{editing ? 'Edit category' : 'Add category'}</DialogTitle>
          <DialogDescription>
            {editing
              ? 'Rename or describe this category, or deactivate it to hide it from new reports.'
              : 'Categories help residents describe the problem and help departments route reports.'}
          </DialogDescription>
        </DialogHeader>

        <form onSubmit={handleSubmit} className="space-y-4" noValidate>
          {formError ? <Alert variant="danger">{formError}</Alert> : null}

          <FormField label="Name" htmlFor="category-name" required error={errors.name}>
            <Input
              id="category-name"
              maxLength={100}
              placeholder="e.g. Street Lighting"
              value={name}
              disabled={saving}
              onChange={(event) => {
                setName(event.target.value);
                clearError('name');
              }}
              aria-invalid={Boolean(errors.name)}
            />
          </FormField>

          <FormField label="Description" htmlFor="category-description" error={errors.description} hint="Optional. What kinds of problems belong in this category.">
            <Textarea
              id="category-description"
              rows={3}
              maxLength={500}
              placeholder="e.g. Broken or flickering street lights, damaged lamp posts."
              value={description}
              disabled={saving}
              onChange={(event) => {
                setDescription(event.target.value);
                clearError('description');
              }}
              aria-invalid={Boolean(errors.description)}
            />
            <p className="text-right text-[11px] text-muted-foreground">{description.length}/500 characters</p>
          </FormField>

          {editing ? (
            <div className="rounded-xl border bg-muted/30 px-4 py-3">
              <div className="flex items-start justify-between gap-4">
                <div>
                  <label htmlFor="category-active-toggle" className="text-sm font-medium text-foreground">
                    Category active
                  </label>
                  <p className="mt-0.5 text-xs leading-relaxed text-muted-foreground">
                    {isActive
                      ? 'Residents can choose this category when reporting a new issue.'
                      : 'Inactive categories are hidden from the report form and filters. Existing issues keep their category.'}
                  </p>
                </div>
                <Toggle id="category-active-toggle" checked={isActive} onCheckedChange={setIsActive} disabled={saving} aria-label="Category active" />
              </div>
            </div>
          ) : null}

          <DialogFooter>
            <Button variant="outline" onClick={() => onOpenChange(false)} disabled={saving}>
              Cancel
            </Button>
            <Button type="submit" loading={saving}>
              {saving ? 'Saving…' : editing ? 'Save changes' : 'Create category'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}

export function CategoriesPage() {
  const { data, loading, error, reload } = useLoad(adminApi.categories, { refreshOnNotification: true });
  const [dialogMode, setDialogMode] = useState<CategoryDialogMode | null>(null);

  const categories = useMemo(() => data ?? [], [data]);
  const activeCount = categories.filter((category) => category.isActive).length;

  return (
    <div>
      <PageHeader
        title="Categories"
        description="The issue types residents can choose when reporting a problem."
        actions={
          <>
            <Button variant="outline" onClick={reload} disabled={loading}>
              <RefreshCw className={loading ? 'animate-spin' : undefined} /> Refresh
            </Button>
            <Button onClick={() => setDialogMode({ type: 'create' })}>
              <PlusCircle /> Add category
            </Button>
          </>
        }
      />

      {error && !data ? (
        <ErrorState message={error} onRetry={reload} />
      ) : loading && !data ? (
        <ListSkeleton rows={5} />
      ) : data && categories.length === 0 ? (
        <EmptyState
          icon={Tags}
          title="No categories yet"
          description="Add a category so residents can describe and report issues."
          action={
            <Button onClick={() => setDialogMode({ type: 'create' })}>
              <PlusCircle /> Add category
            </Button>
          }
        />
      ) : data ? (
        <>
          {error ? <p className="mb-3 text-sm font-medium text-destructive">{error}</p> : null}

          <div className="mb-4 flex flex-wrap items-center gap-x-5 gap-y-1 text-xs text-muted-foreground">
            <span>
              <span className="font-semibold text-foreground">{categories.length}</span> {categories.length === 1 ? 'category' : 'categories'}
            </span>
            <span>
              <span className="font-semibold text-foreground">{activeCount}</span> active
            </span>
          </div>

          <Card className={cn('overflow-hidden transition-opacity', loading && 'opacity-60')} aria-busy={loading}>
            <TableWrap>
              <Table className="min-w-[720px]">
                <TableHeader>
                  <TableRow>
                    <TableHead>Category</TableHead>
                    <TableHead>Description</TableHead>
                    <TableHead className="text-right">Issues reported</TableHead>
                    <TableHead>Status</TableHead>
                    <TableHead className="text-right">Actions</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {categories.map((category) => (
                    <TableRow key={category.id} className={cn(!category.isActive && 'bg-muted/20')}>
                      <TableCell>
                        <div className="flex items-center gap-3">
                          <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary">
                            <Tags className="size-4" aria-hidden="true" />
                          </span>
                          <p className="text-sm font-semibold text-foreground">{category.name}</p>
                        </div>
                      </TableCell>
                      <TableCell className="max-w-[360px]">
                        {category.description ? (
                          <span className="line-clamp-2 text-xs leading-relaxed text-muted-foreground" title={category.description}>
                            {category.description}
                          </span>
                        ) : (
                          <span className="text-xs text-muted-foreground/60">—</span>
                        )}
                      </TableCell>
                      <TableCell className="text-right text-sm font-semibold text-foreground tabular-nums">{formatNumber(category.issueCount)}</TableCell>
                      <TableCell>
                        <ActiveBadge active={category.isActive} />
                      </TableCell>
                      <TableCell className="text-right">
                        <Button variant="outline" size="sm" onClick={() => setDialogMode({ type: 'edit', category })}>
                          <Pencil /> Edit
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableWrap>
          </Card>
        </>
      ) : null}

      {dialogMode ? (
        <CategoryFormDialog
          mode={dialogMode}
          onOpenChange={(open) => {
            if (!open) setDialogMode(null);
          }}
          onSaved={reload}
        />
      ) : null}
    </div>
  );
}
