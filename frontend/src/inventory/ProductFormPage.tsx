import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input, Select } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import { listUnitsOfMeasure } from './unitsOfMeasureApi';
import { createProduct, getProduct, updateProduct, type ProductWriteRequest } from './productsApi';

interface ProductFormValues {
  code: string;
  name: string;
  baseUnitOfMeasureId: string;
  barcode: string;
}

const EMPTY_FORM: ProductFormValues = {
  code: '',
  name: '',
  baseUnitOfMeasureId: '',
  barcode: '',
};

function orNull(value: string): string | null {
  return value.trim() === '' ? null : value.trim();
}

function toRequest(values: ProductFormValues): ProductWriteRequest {
  return {
    code: values.code.trim(),
    name: values.name.trim(),
    baseUnitOfMeasureId: values.baseUnitOfMeasureId,
    barcode: orNull(values.barcode),
  };
}

export default function ProductFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['product', id],
    queryFn: () => getProduct(id!),
    enabled: isEdit,
  });

  // Only active units may be assigned to a product; an archived one that a product already
  // references still appears through `existing.data`, so the select is never left blank for
  // an already-saved product even though it is not offered as a new choice.
  const units = useQuery({
    queryKey: ['units-of-measure', { includeArchived: false, pageSize: 200 }],
    queryFn: () => listUnitsOfMeasure({ includeArchived: false, pageSize: 200 }),
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<ProductFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      code: existing.data.code,
      name: existing.data.name,
      baseUnitOfMeasureId: existing.data.baseUnitOfMeasureId,
      barcode: existing.data.barcode ?? '',
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: ProductFormValues) =>
      isEdit ? updateProduct(id, toRequest(values)) : createProduct(toRequest(values)),
    onSuccess: async (product) => {
      await queryClient.invalidateQueries({ queryKey: ['products'] });
      await queryClient.invalidateQueries({ queryKey: ['product', product.id] });
      navigate(`/inventory/products/${product.id}`);
    },
    onError: (error: unknown) => {
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  const busy = isSubmitting || save.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Ürün yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Ürün yüklenemedi">
        {toMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <Alert tone="danger" title="Düzenleme kapalı">
        Bu ürün arşivlendiği için artık düzenlenemez.
      </Alert>
    );
  }

  // The currently assigned unit is included even if it is archived (see the query comment
  // above), so editing a product never shows an empty selector for a unit that still exists.
  const currentUnit = existing.data;
  const unitOptions = units.data?.items ?? [];
  const showCurrentUnitSeparately =
    currentUnit !== undefined &&
    !unitOptions.some((unit) => unit.id === currentUnit.baseUnitOfMeasureId);

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Ürünü Düzenle' : 'Yeni Ürün'}
        description={
          isEdit
            ? 'Ürün bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir ürün kaydı oluşturun.'
        }
      />

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader title="Ürün Bilgileri" description="Zorunlu alanlar * ile işaretlenmiştir." />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Ürün Kodu *"
              {...register('code', {
                required: 'Ürün kodu zorunludur.',
                maxLength: { value: 50, message: 'Ürün kodu en fazla 50 karakter olabilir.' },
              })}
              error={errors.code?.message}
            />

            <Select
              label="Temel Ölçü Birimi *"
              {...register('baseUnitOfMeasureId', {
                required: 'Bir ölçü birimi seçmelisiniz.',
              })}
              error={
                units.isError ? 'Ölçü birimleri yüklenemedi.' : errors.baseUnitOfMeasureId?.message
              }
            >
              <option value="">Birim seçin</option>
              {showCurrentUnitSeparately && (
                <option value={currentUnit.baseUnitOfMeasureId}>
                  {currentUnit.baseUnitOfMeasureCode ?? currentUnit.baseUnitOfMeasureId} (arşivli)
                </option>
              )}
              {unitOptions.map((unit) => (
                <option key={unit.id} value={unit.id}>
                  {unit.code} · {unit.name}
                </option>
              ))}
            </Select>

            <Input
              label="Ürün Adı *"
              className="md:col-span-2"
              {...register('name', {
                required: 'Ürün adı zorunludur.',
                maxLength: { value: 200, message: 'Ürün adı en fazla 200 karakter olabilir.' },
              })}
              error={errors.name?.message}
            />

            <Input
              label="Barkod"
              hint="İsteğe bağlıdır."
              className="md:col-span-2"
              {...register('barcode', {
                maxLength: { value: 64, message: 'Barkod en fazla 64 karakter olabilir.' },
              })}
              error={errors.barcode?.message}
            />
          </CardBody>

          <CardFooter className="flex flex-wrap items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate('/inventory/products')}
              disabled={busy}
            >
              İptal
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
