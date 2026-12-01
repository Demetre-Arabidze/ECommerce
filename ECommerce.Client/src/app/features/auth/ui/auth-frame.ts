import { Component, input } from '@angular/core';
import { PageHeading } from '../../../shared/ui/page-heading/page-heading';

@Component({
  selector: 'app-auth-frame',
  imports: [PageHeading],
  template: `
    <section class="auth-frame">
      <div class="form-panel">
        <app-page-heading [title]="heading()" />
        <ng-content />
      </div>
      <div class="editorial">
        <img src="images/nexora-hero.jpg" width="1536" height="1024" alt="" />
      </div>
    </section>
  `,
  styleUrl: './auth-frame.scss',
})
export class AuthFrame {
  readonly heading = input.required<string>();
}
