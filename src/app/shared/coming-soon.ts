import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatIconModule } from '@angular/material/icon';
import { ActivatedRoute } from '@angular/router';
import { map } from 'rxjs';
import { TranslatePipe } from '../i18n/i18n.service';
import { ALL_NAV_ITEMS } from '../layout/navigation';

/** Stand-in for pages that are planned but not built yet. */
@Component({
  selector: 'app-coming-soon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatIconModule, TranslatePipe],
  template: `
    <h1 class="page-title">{{ 'nav.' + item()?.key | t }}</h1>
    <div class="empty">
      <mat-icon>{{ item()?.icon ?? 'construction' }}</mat-icon>
      <p>{{ 'comingSoon.text' | t }}</p>
    </div>
  `,
  styles: `
    .empty { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 64px 16px; color: var(--mat-sys-on-surface-variant);
             border: 1px dashed var(--mat-sys-outline-variant); border-radius: 16px; }
    .empty mat-icon { font-size: 40px; width: 40px; height: 40px; }
  `,
})
export class ComingSoon {
  private readonly path = toSignal(inject(ActivatedRoute).url.pipe(map((segments) => '/' + segments.map((s) => s.path).join('/'))));
  protected readonly item = computed(() => ALL_NAV_ITEMS.find((i) => i.path === this.path()));
}
