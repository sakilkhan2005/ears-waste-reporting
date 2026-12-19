import { beforeEach, describe, expect, it } from 'vitest'
import { authHeaders, devUsers, setDevUser } from './session'

describe('dev sign-in', () => {
  beforeEach(() => localStorage.clear())
  it('defaults to the central reviewer', async () => {
    expect((await authHeaders())['X-Dev-Roles']).toBe('Company.All,Invoice.Upload,Invoice.Review,Report.Approve')
  })
  it('sends the chosen user and roles', async () => {
    setDevUser(devUsers[1].user)
    expect(await authHeaders()).toEqual({ 'X-Dev-User': 'contoso.reviewer@ears.local', 'X-Dev-Roles': 'Company.CONTOSO,Invoice.Upload,Invoice.Review,Report.Approve' })
  })
})
