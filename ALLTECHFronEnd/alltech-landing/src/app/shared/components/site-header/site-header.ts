import { Component } from '@angular/core';
import { merchantBaseUrl, merchantSignupUrl } from '../../merchant-links';

@Component({
  selector: 'app-site-header',
  templateUrl: './site-header.html'
})
export class SiteHeader {
  protected readonly portalUrl = merchantBaseUrl;
  protected readonly signupUrl = merchantSignupUrl;
}