import { Component } from '@angular/core';
import { merchantLoginUrl } from '../../merchant-links';

@Component({
  selector: 'app-site-footer',
  templateUrl: './site-footer.html'
})
export class SiteFooter {
  protected readonly loginUrl = merchantLoginUrl;
}