import Link from "next/link";
import { getEmployees, getLocations } from "@/lib/api";
import { Avatar } from "@/components/ui/Avatar";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { Pagination } from "@/components/ui/Pagination";
import { StatusPill } from "@/components/ui/StatusPill";
import { SubmitButton } from "@/components/ui/SubmitButton";
import { EditEmployeeButton } from "./EditEmployeeButton";

export const dynamic = "force-dynamic";

const PAGE_SIZE = 20;

type SearchParams = { page?: string; locationId?: string };

function parsePositiveInt(value: string | undefined): number | undefined {
  const parsed = Number(value);
  return Number.isInteger(parsed) && parsed > 0 ? parsed : undefined;
}

export default async function EmployeesPage({
  searchParams,
}: {
  searchParams: Promise<SearchParams>;
}) {
  const params = await searchParams;
  const page = parsePositiveInt(params.page) ?? 1;
  const locationId = parsePositiveInt(params.locationId);

  const [employeesResult, locations] = await Promise.all([
    getEmployees({ locationId, page, pageSize: PAGE_SIZE }),
    getLocations(),
  ]);
  const { items: employees, totalCount, totalPages } = employeesResult;
  const selectedLocation = locations.find((l) => l.id === locationId);

  const pageHref = (targetPage: number) => {
    const query = new URLSearchParams();
    if (locationId) query.set("locationId", String(locationId));
    query.set("page", String(targetPage));
    return `/employees?${query.toString()}`;
  };

  return (
    <div className="flex flex-col gap-8">
      <PageHeader title="Employees" description="Everyone pulled in from a connected device." />

      {locations.length > 1 && (
        <Card className="p-5">
          <form className="flex flex-wrap items-end gap-4">
            <label className="flex flex-col gap-1.5 text-sm font-medium text-foreground">
              Location
              <select
                name="locationId"
                defaultValue={locationId ?? ""}
                className="rounded-md border border-border-strong bg-surface px-3 py-2 text-sm font-normal text-foreground"
              >
                <option value="">All locations</option>
                {locations.map((l) => (
                  <option key={l.id} value={l.id}>
                    {l.name}
                  </option>
                ))}
              </select>
            </label>
            <SubmitButton pendingLabel="Filtering…">Filter</SubmitButton>
            {locationId && (
              <Link href="/employees" className="text-sm font-medium text-muted underline underline-offset-4 hover:text-foreground">
                Clear filter
              </Link>
            )}
          </form>
        </Card>
      )}

      <Card>
        {employees.length === 0 && selectedLocation ? (
          <EmptyState
            title={`No employees at ${selectedLocation.name} yet`}
            description="Employees appear here after a device at this location is synced."
            action={
              <Link href="/employees" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                Show all locations
              </Link>
            }
          />
        ) : employees.length === 0 ? (
          <EmptyState
            title="No employees synced yet"
            description="Add a device and sync it to bring employee records in automatically."
            action={
              <Link href="/devices" className="text-sm font-medium text-foreground underline underline-offset-4 hover:text-muted">
                Go to devices
              </Link>
            }
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Name</th>
                  <th className="px-4 py-3">Location</th>
                  <th className="px-4 py-3">Device user ID</th>
                  <th className="px-4 py-3">Card number</th>
                  <th className="px-4 py-3">Join date</th>
                  <th className="px-4 py-3">Status</th>
                  <th className="px-4 py-3 text-right">Edit</th>
                </tr>
              </thead>
              <tbody>
                {employees.map((employee) => (
                  <tr key={employee.id} className="border-b border-border last:border-0 hover:bg-background">
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar label={employee.name} />
                        <span className="font-medium text-foreground">{employee.name}</span>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-foreground">{employee.locationName}</td>
                    <td className="px-4 py-3 font-mono text-muted">{employee.deviceUserId}</td>
                    <td className="px-4 py-3 font-mono text-muted">{employee.cardNumber ?? "—"}</td>
                    <td className="px-4 py-3 font-mono text-muted">{employee.joinDate ?? "—"}</td>
                    <td className="px-4 py-3">
                      <StatusPill tone={employee.isActive ? "success" : "neutral"}>
                        {employee.isActive ? "Active" : "Inactive"}
                      </StatusPill>
                    </td>
                    <td className="px-4 py-3">
                      <div className="flex justify-end">
                        <EditEmployeeButton employee={employee} />
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>

      {totalCount > 0 && (
        <Pagination page={page} totalPages={totalPages} buildHref={pageHref} />
      )}
    </div>
  );
}
