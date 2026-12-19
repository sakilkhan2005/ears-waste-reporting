// Who the screens act as.
// - Development: the API trusts X-Dev-User / X-Dev-Roles headers (only in its Development environment), so you can
//   try the screens as different people with the "Signed in as (dev)" switcher.
// - EntraId (Azure): Microsoft sign-in with MSAL; every API call carries an access token for the EARS app
//   registration, and the user's app roles decide what they can see and do.
// MSAL is loaded only when Microsoft sign-in is on, so the development build stays small.
import type { AccountInfo, IPublicClientApplication } from '@azure/msal-browser'

export interface DevUser { label: string; user: string; roles: string[] }

export const devUsers: DevUser[] = [
  { label: 'Central reviewer – all companies', user: 'reviewer@ears.local', roles: ['Company.All', 'Invoice.Upload', 'Invoice.Review', 'Report.Approve'] },
  { label: 'CONTOSO reviewer and approver', user: 'contoso.reviewer@ears.local', roles: ['Company.CONTOSO', 'Invoice.Upload', 'Invoice.Review', 'Report.Approve'] },
  { label: 'NORTHWIND uploader', user: 'northwind.uploader@ears.local', roles: ['Company.NORTHWIND', 'Invoice.Upload'] },
  { label: 'FABRIKAM viewer (read only)', user: 'fabrikam.viewer@ears.local', roles: ['Company.FABRIKAM'] },
]

export type AuthConfig =
  | { mode: 'Development' }
  | { mode: 'EntraId'; clientId: string; authority: string; scopes: string[] }

const key = 'ears.devUser'
let config: AuthConfig = { mode: 'Development' }
let msal: IPublicClientApplication | null = null

export const authMode = () => config.mode

export function currentDevUser(): DevUser {
  const saved = localStorage.getItem(key)
  return devUsers.find(u => u.user === saved) ?? devUsers[0]
}

export function setDevUser(user: string) {
  localStorage.setItem(key, user)
}

/**
 * Reads the sign-in settings from the API and, in Azure, signs the user in with Microsoft.
 * Returns false while the browser is being redirected to the sign-in page.
 */
export async function startAuth(): Promise<boolean> {
  const response = await fetch('/api/auth-config')
  if (!response.ok) throw new Error(`Cannot read sign-in settings (${response.status})`)
  config = await response.json()
  if (config.mode !== 'EntraId') return true

  const { createStandardPublicClientApplication } = await import('@azure/msal-browser')
  msal = await createStandardPublicClientApplication({
    auth: { clientId: config.clientId, authority: config.authority, redirectUri: window.location.origin, postLogoutRedirectUri: window.location.origin },
    cache: { cacheLocation: 'sessionStorage' }, // tokens do not outlive the browser tab session
  })
  const result = await msal.handleRedirectPromise()
  const account = result?.account ?? msal.getActiveAccount() ?? msal.getAllAccounts()[0]
  if (!account) {
    await msal.loginRedirect({ scopes: config.scopes, redirectStartPage: window.location.href })
    return false
  }
  msal.setActiveAccount(account)
  return true
}

export function signedInAccount(): AccountInfo | null {
  return msal?.getActiveAccount() ?? null
}

export async function signOut() {
  await msal?.logoutRedirect({ account: msal.getActiveAccount() })
}

export async function authHeaders(): Promise<Record<string, string>> {
  if (config.mode !== 'EntraId' || !msal) {
    const u = currentDevUser()
    return { 'X-Dev-User': u.user, 'X-Dev-Roles': u.roles.join(',') }
  }
  try {
    const token = await msal.acquireTokenSilent({ scopes: config.scopes })
    return { Authorization: `Bearer ${token.accessToken}` }
  } catch (e) {
    if ((e as { name?: string }).name === 'InteractionRequiredAuthError') await msal.acquireTokenRedirect({ scopes: config.scopes })
    throw e
  }
}
