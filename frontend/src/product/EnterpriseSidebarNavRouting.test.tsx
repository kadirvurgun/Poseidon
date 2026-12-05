import { cleanup, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, expect, it, vi } from 'vitest'
import { Wrench } from 'lucide-react'
import { EnterpriseSidebarNav, type SidebarDestination } from './EnterpriseSidebarNav'
import { enterpriseSections } from './enterprise-sections'

afterEach(cleanup)
const items: SidebarDestination[] = [
  ['people-workspace', 'People and organisation'], ['safety-events', 'Events and near misses'], ['role-uat', 'Role UAT records'], ['pilot-gate', 'Pilot go/no-go review'],
].map(([key, label]) => ({ key, label, href: '/app/' + key, icon: Wrench }))

it('U-22 keeps UAT and pilot screens out of the product sections, in a separate last "Project area" group', () => {
  const product = enterpriseSections.filter(section => section.key !== 'project').flatMap(section => section.keys)
  for (const key of ['role-uat', 'pilot-gate', 'pilot-program', 'pilot-mode', 'customer-value', 'tug-demo-journey']) expect(product).not.toContain(key)
  expect(enterpriseSections.at(-1)?.key).toBe('project')
  render(<EnterpriseSidebarNav items={items} currentKey="people-workspace" language="en" onNavigate={vi.fn()} />)
  expect(screen.getByRole('button', { name: 'Project area' })).toBeInTheDocument()
})

it('U-01 finds the page that delivers an analysis screen by its analysis name', async () => {
  const user = userEvent.setup()
  render(<EnterpriseSidebarNav items={items} currentKey="people-workspace" language="en" onNavigate={vi.fn()} />)
  await user.type(screen.getByRole('searchbox'), 'Position definitions')
  expect(screen.getByRole('button', { name: 'People and organisation' })).toBeVisible()
  expect(screen.queryByRole('button', { name: 'Events and near misses' })).not.toBeInTheDocument()
  await user.clear(screen.getByRole('searchbox'))
  await user.type(screen.getByRole('searchbox'), 'near miss register')
  expect(screen.getByRole('button', { name: 'Events and near misses' })).toBeVisible()
})
