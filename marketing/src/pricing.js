// Leave offers empty until commercial approval. Amounts are integer minor units.
// Each future entry must specify a name, currency, amountMinor, period and scope.
export const pricing = {
  offers: [],
  options: [
    ['website', 'Complete website + booking API'],
    ['api', 'Booking API only'],
    ['none', 'Operations only'],
    ['advice', 'Help me choose'],
  ],
}
export function publishedOffers() {
  return pricing.offers
    .map(({ name, currency, amountMinor, period, scope }) => {
      if (
        !name ||
        !scope ||
        !['monthly', 'yearly', 'once'].includes(period) ||
        !['LKR', 'USD'].includes(currency) ||
        !Number.isSafeInteger(amountMinor) ||
        amountMinor < 0
      )
        throw new Error('Invalid offer')
      const price = new Intl.NumberFormat('en-LK', { style: 'currency', currency }).format(amountMinor / 100)
      return '<h3>' + name + '</h3><p>' + price + ' · ' + period + ' · ' + scope + '</p>'
    })
    .join('')
}
