import Link from "next/link";
import { getLocations } from "@/lib/api";
import { Avatar } from "@/components/ui/Avatar";
import { Card } from "@/components/ui/Card";
import { EmptyState } from "@/components/ui/EmptyState";
import { PageHeader } from "@/components/ui/PageHeader";
import { AddLocationButton } from "./AddLocationButton";
import { DeleteLocationButton } from "./DeleteLocationButton";
import { EditLocationButton } from "./EditLocationButton";

export const dynamic = "force-dynamic";

export default async function LocationsPage() {
  const locations = await getLocations();

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Locations"
        description="Sites with their own devices and staff. Employee IDs only need to be unique within a location."
        action={<AddLocationButton />}
      />

      <Card>
        {locations.length === 0 ? (
          <EmptyState
            title="No locations yet"
            description="Add a location for each site, then assign its devices to it."
          />
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full border-collapse text-sm">
              <thead>
                <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                  <th className="px-4 py-3">Name</th>
                  <th className="px-4 py-3">Address</th>
                  <th className="px-4 py-3 text-right">Devices</th>
                  <th className="px-4 py-3 text-right">Employees</th>
                  <th className="px-4 py-3">
                    <span className="sr-only">Actions</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {locations.map((location) => (
                  <tr key={location.id} className="border-b border-border last:border-0 hover:bg-background">
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar label={location.name} />
                        <span className="font-medium text-foreground">{location.name}</span>
                      </div>
                    </td>
                    <td className="px-4 py-3 text-muted">{location.address ?? "—"}</td>
                    <td className="px-4 py-3 text-right font-mono text-foreground">{location.deviceCount}</td>
                    <td className="px-4 py-3 text-right font-mono">
                      <Link
                        href={`/employees?locationId=${location.id}`}
                        className="text-foreground underline-offset-4 hover:underline"
                        aria-label={`${location.employeeCount} employees at ${location.name}`}
                      >
                        {location.employeeCount}
                      </Link>
                    </td>
                    <td className="px-4 py-3">
                      <div className="flex items-center justify-end gap-2">
                        <EditLocationButton location={location} />
                        <DeleteLocationButton location={location} />
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  );
}
