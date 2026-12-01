import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-wordmark',
  imports: [RouterLink],
  template: `
    <a routerLink="/" class="wordmark" aria-label="Nexora home">
      <span class="mark" aria-hidden="true">
        <svg viewBox="0 0 32 32" width="22" height="22" fill="none">
          <path
            d="M7.5 24.5v-17h5.2l6.6 10.8V7.5h5.2v17h-5.2l-6.6-10.8v10.8H7.5Z"
            fill="currentColor"
          />
        </svg>
      </span>
      <span>Nexora</span>
    </a>
  `,
  styles: `
    .wordmark {
      display: inline-flex;
      align-items: center;
      gap: var(--space-3);
      width: fit-content;
      color: var(--color-text);
      font-size: 1.625rem;
      font-weight: 750;
      letter-spacing: -0.065em;
      line-height: 1;
      text-decoration: none;
    }

    .mark {
      display: grid;
      width: 2.25rem;
      height: 2.25rem;
      place-items: center;
      border-radius: var(--radius-control);
      background: var(--color-action);
      color: var(--color-on-primary);
    }
  `,
})
export class Wordmark {}
