import { Component, effect, input, output } from '@angular/core';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { LucideStar } from '@lucide/angular';
import { ApiError } from '../../../core/http/api-error';
import { ManageProductReviewDto, SaveProductReviewDto } from './review.models';

function nonblankComment(control: AbstractControl<string>): ValidationErrors | null {
  return control.value.trim() ? null : { required: true };
}

function wholeRating(control: AbstractControl<number | null>): ValidationErrors | null {
  return control.value === null || Number.isInteger(control.value) ? null : { wholeRating: true };
}

@Component({
  selector: 'app-review-editor',
  imports: [LucideStar, ReactiveFormsModule],
  templateUrl: './review-editor.html',
  styleUrl: './review-editor.scss',
})
export class ReviewEditor {
  readonly review = input<ManageProductReviewDto | null>(null);
  readonly busy = input(false);
  readonly failure = input<ApiError | null>(null);
  readonly saved = output<SaveProductReviewDto>();
  readonly cancelled = output<void>();

  protected readonly ratings = [1, 2, 3, 4, 5] as const;
  protected readonly form = new FormGroup({
    rating: new FormControl<number | null>(null, {
      validators: [Validators.required, Validators.min(1), Validators.max(5), wholeRating],
    }),
    title: new FormControl('', { nonNullable: true, validators: Validators.maxLength(150) }),
    comment: new FormControl('', {
      nonNullable: true,
      validators: [nonblankComment, Validators.maxLength(2000)],
    }),
  });

  constructor() {
    effect(() => {
      const review = this.review();
      this.form.reset({
        rating: review?.rating ?? null,
        title: review?.title ?? '',
        comment: review?.comment ?? '',
      });
    });
  }

  protected validationMessage(field: 'rating' | 'title' | 'comment'): string | undefined {
    const errors = this.failure()?.fieldErrors;
    const server = Object.entries(errors ?? {}).find(
      ([key]) => key.replace(/^\$\./, '').toLowerCase() === field,
    );
    if (server) return server[1].join(' ');

    const control = this.form.controls[field];
    if (!control.touched || !control.invalid) return undefined;
    if (field === 'rating') return 'Choose a rating from 1 to 5 stars.';
    if (field === 'title') return 'Use 150 characters or fewer.';
    return control.hasError('required')
      ? 'Enter a review comment.'
      : 'Use 2,000 characters or fewer.';
  }

  protected submit(): void {
    if (this.busy()) return;
    this.form.markAllAsTouched();
    const { rating, title, comment } = this.form.getRawValue();
    if (this.form.invalid || rating === null) return;

    this.saved.emit({ rating, title: title.trim() || null, comment: comment.trim() });
  }
}
