import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

@Component({
  selector: 'app-placeholder',
  imports: [RouterLink],
  templateUrl: './placeholder.html',
  styleUrl: './placeholder.scss'
})
export class Placeholder {
  private readonly route = inject(ActivatedRoute);

  readonly title = signal(
    (this.route.snapshot.routeConfig?.title ?? 'Module') as string
  );
}