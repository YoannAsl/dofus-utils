import { createFileRoute } from "@tanstack/react-router";
import { ShatterCalculator } from "@/components/brisage/shatter-calculator";
import { PageHeader } from "@/components/common";

export const Route = createFileRoute("/brisage")({
  component: BrisagePage,
});

function BrisagePage() {
  return (
    <>
      <PageHeader title="Rentabilité du brisage" />
      <ShatterCalculator />
    </>
  );
}
