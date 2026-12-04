import { Component } from '@angular/core';
import {
  merchantBaseUrl,
  merchantLoginUrl,
  merchantSignupUrl
} from '../../shared/merchant-links';

@Component({
  selector: 'app-home',
  templateUrl: './home.html'
})
export class Home {
  protected readonly requestBody = `{
  "amount": 500,
  "currency": "ETB",
  "reference": "ORDER-10001",
  "paymentMethod": "TELEBIRR"
}`;

  protected readonly portalUrl = merchantBaseUrl;
  protected readonly signupUrl = merchantSignupUrl;
  protected readonly loginUrl = merchantLoginUrl;
}