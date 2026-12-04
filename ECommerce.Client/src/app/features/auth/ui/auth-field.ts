import { Component, input, linkedSignal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { LucideEye, LucideEyeOff } from '@lucide/angular';

@Component({
  selector: 'app-auth-field',
  imports: [ReactiveFormsModule, LucideEye, LucideEyeOff],
  template: `
    @let errorId = error() ? fieldId() + '-error' : null;
    @let hintId = hint() ? fieldId() + '-hint' : null;
    <label [for]="fieldId()">{{ label() }}</label>
    <div class="control" [class.has-toggle]="type() === 'password'">
      <input
        [id]="fieldId()"
        [type]="visible() ? 'text' : type()"
        [formControl]="control()"
        [attr.autocomplete]="autocomplete()"
        [attr.maxlength]="maxLength()"
        [attr.aria-invalid]="!!error()"
        [attr.aria-describedby]="errorId && hintId ? errorId + ' ' + hintId : (errorId ?? hintId)"
        required
      />
      @if (type() === 'password') {
        <button
          class="icon-button visibility"
          type="button"
          [attr.aria-label]="(visible() ? 'Hide ' : 'Show ') + label().toLowerCase()"
          (click)="visible.set(!visible())"
        >
          @if (visible()) {
            <svg lucideEyeOff aria-hidden="true"></svg>
          } @else {
            <svg lucideEye aria-hidden="true"></svg>
          }
        </button>
      }
    </div>
    @if (hint(); as description) {
      <p class="hint" [attr.id]="hintId">{{ description }}</p>
    }
    @if (error(); as message) {
      <p class="error" [attr.id]="errorId">{{ message }}</p>
    }
  `,
  styleUrl: './auth-field.scss',
})
export class AuthField {
  readonly control = input.required<FormControl<string>>();
  readonly fieldId = input.required<string>();
  readonly label = input.required<string>();
  readonly autocomplete = input.required<string>();
  readonly type = input<'text' | 'email' | 'password'>('text');
  readonly maxLength = input<number>();
  readonly hint = input<string>();
  readonly error = input<string>();
  readonly visibilityReset = input(0);
  protected readonly visible = linkedSignal({
    source: this.visibilityReset,
    computation: () => false,
  });
}
