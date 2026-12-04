import {
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { LucidePlus } from '@lucide/angular';
import { AuthService } from '../../../core/auth/auth.service';
import { ContentState } from '../../../shared/ui/content-state/content-state';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';
import { CategoriesApi } from '../../categories/categories-api';
import { StaffConfirm } from '../staff-confirm';
import { StaffFeedback } from '../staff-feedback';
import { staffResource, staffUser, staffWrite } from '../staff-resource';
import { imageUrl, optionalText, requiredText, storedImageUrlLimit } from '../staff-validation';
import { availableParents, categoryRows } from './category-hierarchy';

type Editor =
  | { readonly kind: 'create'; readonly parentId: number | null }
  | { readonly kind: 'edit'; readonly id: number };

@Component({
  selector: 'app-staff-categories',
  imports: [
    ContentState,
    LucidePlus,
    PageHeading,
    ReactiveFormsModule,
    StaffConfirm,
    StaffFeedback,
  ],
  templateUrl: './staff-categories-page.html',
  styleUrl: './staff-categories-page.scss',
})
export class StaffCategoriesPage {
  private readonly api = inject(CategoriesApi);
  private readonly builder = inject(FormBuilder);
  protected readonly auth = inject(AuthService);
  private readonly user = staffUser();
  private readonly nameInput = viewChild<ElementRef<HTMLInputElement>>('categoryName');
  protected readonly categories = staffResource(signal(true), () => this.api.getAll());
  protected readonly editor = linkedSignal<object | null, Editor | null>({
    source: this.user,
    computation: () => null,
  });
  protected readonly removing = linkedSignal<object | null, number | null>({
    source: this.user,
    computation: () => null,
  });
  private readonly editId = computed(() => {
    const editor = this.editor();
    return editor?.kind === 'edit' ? editor.id : null;
  });
  protected readonly detail = staffResource(this.editId, (id) => this.api.getById(id));
  protected readonly change = staffWrite(this.user);
  private readonly items = computed(() => {
    const state = this.categories.state();
    return state.status === 'loaded' ? state.value : [];
  });
  protected readonly rows = computed(() => categoryRows(this.items()));
  protected readonly rootConnectedIds = computed(
    () => new Set(availableParents(this.items(), null).map((item) => item.id)),
  );
  protected readonly urlLimit = storedImageUrlLimit;
  protected readonly hasDetached = computed(() => this.rows().some((row) => row.detached));
  protected readonly parents = computed(() => availableParents(this.items(), this.editId()));
  protected readonly form = this.builder.group({
    name: this.builder.nonNullable.control('', requiredText(2, 100)),
    description: this.builder.nonNullable.control('', Validators.maxLength(500)),
    imageUrl: this.builder.nonNullable.control('', imageUrl(false)),
    parentId: this.builder.control<number | null>(null),
  });

  constructor() {
    effect(() => this.nameInput()?.nativeElement.focus());
    effect(() => {
      const state = this.detail.state();
      const editor = this.editor();
      if (editor?.kind === 'edit' && state.status === 'loaded') {
        this.form.reset({
          ...state.value,
          description: state.value.description ?? '',
          imageUrl: state.value.imageUrl ?? '',
        });
      } else {
        this.form.reset({
          name: '',
          description: '',
          imageUrl: '',
          parentId: editor?.kind === 'create' ? editor.parentId : null,
        });
      }
    });
  }

  protected open(editor: Editor | null): void {
    if (this.change.blocked()) return;
    this.removing.set(null);
    this.change.reset();
    this.editor.set(editor);
  }

  protected parentAllowed(id: number | null): boolean {
    return id === null || this.parents().some((category) => category.id === id);
  }

  protected save(): void {
    const editor = this.editor();
    if (
      !editor ||
      this.change.blocked() ||
      this.categories.state().status !== 'loaded' ||
      (editor.kind === 'edit' && this.detail.state().status !== 'loaded')
    )
      return;
    this.form.markAllAsTouched();
    const { name, description, imageUrl, parentId } = this.form.getRawValue();
    if (this.form.invalid || !this.parentAllowed(parentId)) return;

    const fields = {
      name: name.trim(),
      description: optionalText(description),
      imageUrl: optionalText(imageUrl),
      parentId,
    };
    const request =
      editor.kind === 'create' ? this.api.create(fields) : this.api.update(editor.id, fields);
    this.change.run(
      request,
      editor.kind === 'create' ? 'Category created.' : 'Category updated.',
      () => {
        this.editor.set(null);
        this.categories.refresh();
      },
    );
  }

  protected remove(id: number): void {
    if (!this.auth.hasAdministratorAccess() || this.removing() !== id) return;
    this.removing.set(null);
    this.change.run(this.api.remove(id), 'Category deleted.', () => this.categories.refresh());
  }

  protected reload(): void {
    this.change.reset();
    this.removing.set(null);
    this.editor.set(null);
    this.categories.refresh();
  }
}
