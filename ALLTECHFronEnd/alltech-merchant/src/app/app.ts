import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { SessionTimeoutService } from './core/services/session-timeout.service';
import { TabSessionService } from './core/services/tab-session.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App {
  private readonly sessionTimeout = inject(SessionTimeoutService);
  private readonly tabSession = inject(TabSessionService);

  constructor() {
    this.tabSession.init();
    this.sessionTimeout.start();
  }
}