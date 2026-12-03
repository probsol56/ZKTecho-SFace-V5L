import { Card } from "@/components/ui/Card";
import { PageHeader } from "@/components/ui/PageHeader";
import { TableSkeleton } from "@/components/ui/Skeleton";

export default function LocationsLoading() {
  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Locations"
        description="Sites with their own devices and staff. Employee IDs only need to be unique within a location."
      />
      <Card>
        <TableSkeleton columns={5} rows={3} />
      </Card>
    </div>
  );
}
